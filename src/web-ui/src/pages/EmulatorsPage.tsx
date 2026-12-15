import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { Button } from '../components/ui/Button';
import { ConfirmDialog } from '../components/ui/ConfirmDialog';
import { PageHeader } from '../components/ui/PageHeader';
import { SidePanel } from '../components/ui/SidePanel';
import { BulkApplyDialog } from '../components/emulators/BulkApplyDialog';
import { CreateEmulatorForm } from '../components/emulators/CreateEmulatorForm';
import { DeleteEmulatorDialog } from '../components/emulators/DeleteEmulatorDialog';
import { EmulatorList } from '../components/emulators/EmulatorList';
import { EmulatorSettingsForm } from '../components/emulators/EmulatorSettingsForm';
import { RecommendedSettingsCard } from '../components/emulators/RecommendedSettingsCard';
import { EMPTY_TEXT, NOT_AVAILABLE_TEXT, hasDifferences, summaryText } from '../components/emulators/emulatorText';
import { usePolling } from '../hooks/usePolling';
import {
  EmulatorApiError,
  applyRecommended,
  changeEmulatorSettings,
  createEmulator,
  deleteEmulator,
  dismissEmulatorJob,
  getRecommended,
  listEmulatorTypes,
  listEmulators,
  retryEmulatorJob,
  saveRecommended,
  startEmulator,
  stopEmulator,
  type EmulatorList as EmulatorListDto,
  type EmulatorQueueRef,
  type EmulatorRow,
  type EmulatorSettings,
  type EmulatorTypes,
  type RecommendedSettings
} from '../services/emulatorsApi';
import './EmulatorsPage.css';

export const EMULATORS_AREA_PATH = '/emulators';
export const EMULATORS_POLL_INTERVAL_MS = 3000;

type PageError = { message: string; fixSteps: string[] };

const toPageError = (err: unknown, fallback: string): PageError => {
  if (err instanceof EmulatorApiError) return { message: err.message, fixSteps: err.fixSteps };
  return { message: err instanceof Error ? err.message : fallback, fixSteps: [] };
};

type Panel = { kind: 'settings'; row: EmulatorRow } | { kind: 'create' } | null;

/** Feature 234: the Emulators page (Settings > Emulators, or More > Emulators). */
export const EmulatorsPage: React.FC = () => {
  const [list, setList] = useState<EmulatorListDto | null>(null);
  const [types, setTypes] = useState<EmulatorTypes | null>(null);
  const [recommended, setRecommended] = useState<RecommendedSettings | null>(null);
  const [error, setError] = useState<PageError | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [panel, setPanel] = useState<Panel>(null);
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);
  const [restartAsk, setRestartAsk] = useState<{ row: EmulatorRow; changed: EmulatorSettings } | null>(null);
  const [stopAsk, setStopAsk] = useState<{ row: EmulatorRow; text: string } | null>(null);
  const [deleteOf, setDeleteOf] = useState<EmulatorRow | null>(null);
  const [deleteQueues, setDeleteQueues] = useState<EmulatorQueueRef[]>([]);
  const [canSkipBackup, setCanSkipBackup] = useState(false);
  const [bulkOpen, setBulkOpen] = useState(false);

  const load = useCallback(async () => {
    try {
      const next = await listEmulators();
      setList(next);
      setError((current) => (current && current.message.startsWith('The emulators could not') ? null : current));
    } catch (err) {
      setError(toPageError(err, 'The emulators could not be loaded.'));
    }
  }, []);

  useEffect(() => {
    void load();
    listEmulatorTypes().then(setTypes).catch(() => { /* The page works with no types. The forms stay off. */ });
    getRecommended().then(setRecommended).catch(() => { /* The card stays hidden. */ });
  }, [load]);

  usePolling(() => { void load(); }, { intervalMs: EMULATORS_POLL_INTERVAL_MS, enabled: true });

  const rows = useMemo(() => list?.items ?? [], [list]);
  const type = types?.items?.[0] ?? null;
  const differing = useMemo(() => rows.filter((r) => r.key && hasDifferences(r) && r.state !== 'creating' && r.state !== 'deleting'), [rows]);
  const anyAvailable = list?.anyTypeAvailable === true;

  const run = async (action: () => Promise<void>, onFail?: (err: unknown) => boolean) => {
    setBusy(true);
    setError(null);
    setFieldErrors({});
    try {
      await action();
    } catch (err) {
      if (!onFail || !onFail(err)) {
        setError(toPageError(err, 'The action failed.'));
        if (err instanceof EmulatorApiError) setFieldErrors(err.fields);
      }
    } finally {
      setBusy(false);
      void load();
    }
  };

  const saveSettings = (row: EmulatorRow, changed: EmulatorSettings, confirmRestart: boolean) =>
    run(async () => {
      await changeEmulatorSettings(row.key as string, changed, confirmRestart);
      setPanel(null);
      setRestartAsk(null);
      setNotice(`The settings of ${row.name} are saved.`);
    });

  const onSettingsSubmit = (row: EmulatorRow, changed: EmulatorSettings) => {
    if (row.state === 'running') setRestartAsk({ row, changed });
    else void saveSettings(row, changed, false);
  };

  const doStop = (row: EmulatorRow, confirm: boolean) =>
    run(async () => {
      await stopEmulator(row.key as string, confirm);
      setStopAsk(null);
      setNotice(`${row.name} is stopped.`);
    }, (err) => {
      if (err instanceof EmulatorApiError && err.code === 'confirmation_required') {
        setStopAsk({ row, text: err.message });
        return true;
      }
      return false;
    });

  const doStart = (row: EmulatorRow) =>
    run(async () => {
      await startEmulator(row.key as string);
      setNotice(`${row.name} starts.`);
    });

  const doCreate = (request: { name: string; copyFromKey?: string; applyRecommended: boolean }) =>
    run(async () => {
      const job = await createEmulator(request);
      setPanel(null);
      setNotice(`${job.kind === 'copy' ? 'The copy' : 'The new emulator'} ${request.name} is in the line.`);
    });

  const doDelete = (row: EmulatorRow, skipBackup: boolean) =>
    run(async () => {
      await deleteEmulator(row.key as string, skipBackup);
      setDeleteOf(null);
      setDeleteQueues([]);
      setNotice(`${row.name} is in the line for delete.`);
    }, (err) => {
      if (err instanceof EmulatorApiError && err.code === 'emulator_used_by_queues') {
        setDeleteQueues(err.queues);
        return true;
      }
      if (err instanceof EmulatorApiError && err.code === 'skip_backup_not_allowed') {
        setCanSkipBackup(false);
      }
      return false;
    });

  const doBulk = (keys: string[], confirmRestart: boolean) =>
    run(async () => {
      const result = await applyRecommended(keys, confirmRestart);
      setBulkOpen(false);
      setNotice(`${result.jobs.length} ${result.jobs.length === 1 ? 'emulator is' : 'emulators are'} in the line.`);
    });

  const doSaveRecommended = (settings: EmulatorSettings) =>
    run(async () => {
      if (!type) return;
      setRecommended(await saveRecommended(type.typeId, settings));
      setNotice('The recommended settings are saved.');
    });

  const openDelete = (row: EmulatorRow) => {
    setDeleteQueues([]);
    setCanSkipBackup(row.lastJob?.kind === 'delete' && row.lastJob.errorCode === 'backup_failed');
    setDeleteOf(row);
  };

  const sources = rows.filter((r) => r.key);
  const summary = list ? summaryText(list.recommendedCount, list.notRecommendedCount) : '';
  const panelRow = panel?.kind === 'settings' ? panel.row : null;

  return (
    <div className="emulators">
      <PageHeader
        title="Emulators"
        actions={(
          <Button variant="primary" icon="add" disabled={!anyAvailable || !type} onClick={() => { setFieldErrors({}); setPanel({ kind: 'create' }); }}>
            Create emulator
          </Button>
        )}
      />
      {error && (
        <div className="emulators__error" role="alert">
          <p>{error.message}</p>
          {error.fixSteps.length > 0 && <ul>{error.fixSteps.map((s) => <li key={s}>{s}</li>)}</ul>}
        </div>
      )}
      {notice && <p className="emulators__notice" role="status">{notice}</p>}

      {list && !anyAvailable && <p className="emulators__empty">{NOT_AVAILABLE_TEXT}</p>}
      {list && anyAvailable && rows.length === 0 && <p className="emulators__empty">{EMPTY_TEXT}</p>}

      {summary && (
        <div className="emulators__summary">
          <span>{summary}</span>
          {differing.length > 0 && <Button onClick={() => setBulkOpen(true)} disabled={busy}>Apply recommended to all</Button>}
        </div>
      )}

      {rows.length > 0 && (
        <EmulatorList
          rows={rows}
          selectedKey={panelRow?.key ?? null}
          actionsOff={busy}
          onStart={(row) => void doStart(row)}
          onStop={(row) => void doStop(row, false)}
          onSettings={(row) => { setFieldErrors({}); setPanel({ kind: 'settings', row }); }}
          onDelete={openDelete}
          onRetry={(row) => { if (row.lastJob) void run(async () => { await retryEmulatorJob(row.lastJob!.id); }); }}
          onDismiss={(row) => { if (row.lastJob) void run(async () => { await dismissEmulatorJob(row.lastJob!.id); }); }}
        />
      )}

      {recommended && type && anyAvailable && (
        <RecommendedSettingsCard
          recommended={recommended}
          type={type}
          hostCpuCores={types?.hostCpuCores ?? 0}
          hostMemoryMb={types?.hostMemoryMb ?? 0}
          busy={busy}
          fieldErrors={fieldErrors}
          onSave={(settings) => void doSaveRecommended(settings)}
        />
      )}

      <SidePanel
        open={panel !== null}
        title={panel?.kind === 'create' ? 'Create emulator' : panelRow ? `Settings of ${panelRow.name}` : ''}
        onClose={() => setPanel(null)}
      >
        {panel?.kind === 'settings' && panelRow && type && (
          <EmulatorSettingsForm
            key={panelRow.key ?? panelRow.name}
            current={panelRow.settings}
            effectiveFrameRate={panelRow.effectiveFrameRate}
            limits={type.limits}
            capabilities={type.capabilities}
            hostCpuCores={types?.hostCpuCores ?? 0}
            hostMemoryMb={types?.hostMemoryMb ?? 0}
            running={panelRow.state === 'running'}
            rootLocked={panelRow.rootLocked}
            busy={busy}
            fieldErrors={fieldErrors}
            onSubmit={(changed) => onSettingsSubmit(panelRow, changed)}
            onCancel={() => setPanel(null)}
          />
        )}
        {panel?.kind === 'create' && type && (
          <CreateEmulatorForm
            sources={sources}
            existingNames={rows.map((r) => r.name)}
            limits={type.limits}
            busy={busy}
            fieldErrors={fieldErrors}
            onSubmit={(request) => void doCreate(request)}
            onCancel={() => setPanel(null)}
          />
        )}
      </SidePanel>

      <ConfirmDialog
        open={restartAsk !== null}
        title="Restart the emulator?"
        message={restartAsk ? `${restartAsk.row.name} is running. GameBot stops it, saves the settings, and starts it again.` : ''}
        confirmText="Restart and save"
        busy={busy}
        onConfirm={() => { if (restartAsk) void saveSettings(restartAsk.row, restartAsk.changed, true); }}
        onCancel={() => setRestartAsk(null)}
      />
      <ConfirmDialog
        open={stopAsk !== null}
        title="Stop the emulator?"
        message={stopAsk?.text ?? ''}
        confirmText="Stop"
        danger
        busy={busy}
        onConfirm={() => { if (stopAsk) void doStop(stopAsk.row, true); }}
        onCancel={() => setStopAsk(null)}
      />
      <DeleteEmulatorDialog
        row={deleteOf}
        busy={busy}
        blockingQueues={deleteQueues}
        canSkipBackup={canSkipBackup}
        onConfirm={(skip) => { if (deleteOf) void doDelete(deleteOf, skip); }}
        onCancel={() => { setDeleteOf(null); setDeleteQueues([]); }}
      />
      <BulkApplyDialog open={bulkOpen} rows={differing} busy={busy} onConfirm={(keys, restart) => void doBulk(keys, restart)} onCancel={() => setBulkOpen(false)} />
    </div>
  );
};
