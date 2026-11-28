import React, { useCallback, useEffect, useRef, useState } from 'react';
import {
  BackupSelection,
  ConflictReport,
  RestoreResult,
  downloadBackup,
  validateRestore,
  applyRestore
} from '../services/backup';
import { listCommands, CommandDto } from '../services/commands';
import { getJson } from '../lib/api';
import { FormSection } from '../components/unified/FormLayout';
import { Button, CheckboxList, ConfirmDialog, FooterBar, PageHeader, SegmentedControl } from '../components/ui';

type SequenceItem = { id: string; name: string };

type Mode = 'backup' | 'restore';

type RestorePhase =
  | { kind: 'idle' }
  | { kind: 'uploading' }
  | { kind: 'conflict_report'; report: ConflictReport; file: File }
  | { kind: 'applying'; report: ConflictReport }
  | { kind: 'success'; result: RestoreResult }
  | { kind: 'error'; message: string };

const MODE_OPTIONS: Array<{ value: Mode; label: string }> = [
  { value: 'backup', label: 'Backup' },
  { value: 'restore', label: 'Restore' },
];

const conflictCount = (report: ConflictReport) =>
  report.conflictingCommandNames.length + report.conflictingSequenceNames.length + report.conflictingImageIds.length;

const totalCount = (report: ConflictReport) => report.totalCommands + report.totalSequences + report.totalImages;

export const BackupRestorePage: React.FC = () => {
  const [mode, setMode] = useState<Mode>('backup');
  const [commands, setCommands] = useState<CommandDto[]>([]);
  const [sequences, setSequences] = useState<SequenceItem[]>([]);
  const [loadingLists, setLoadingLists] = useState(true);
  const [listsError, setListsError] = useState<string | null>(null);

  const [selectedCommandIds, setSelectedCommandIds] = useState<Set<string>>(new Set());
  const [selectedSequenceIds, setSelectedSequenceIds] = useState<Set<string>>(new Set());
  const [backupLoading, setBackupLoading] = useState(false);
  const [backupError, setBackupError] = useState<string | null>(null);

  const [restorePhase, setRestorePhase] = useState<RestorePhase>({ kind: 'idle' });
  const [selectedFileName, setSelectedFileName] = useState<string | null>(null);
  const [confirmOpen, setConfirmOpen] = useState(false);
  const fileInputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    let cancelled = false;
    const load = async () => {
      try {
        const [cmds, seqs] = await Promise.all([
          listCommands(),
          getJson<SequenceItem[]>('/api/sequences')
        ]);
        if (!cancelled) {
          setCommands(cmds ?? []);
          setSequences((seqs as SequenceItem[]) ?? []);
        }
      } catch (err) {
        if (!cancelled) setListsError(err instanceof Error ? err.message : 'Failed to load lists.');
      } finally {
        if (!cancelled) setLoadingLists(false);
      }
    };
    load();
    return () => { cancelled = true; };
  }, []);

  const selectedCount = selectedCommandIds.size + selectedSequenceIds.size;
  const nothingSelected = selectedCount === 0;
  const nothingAvailable = commands.length === 0 && sequences.length === 0;

  const handleDownloadBackup = async () => {
    setBackupError(null);
    setBackupLoading(true);
    try {
      const selection: BackupSelection = {
        commandIds: Array.from(selectedCommandIds),
        sequenceIds: Array.from(selectedSequenceIds)
      };
      await downloadBackup(selection);
    } catch (err) {
      setBackupError(err instanceof Error ? err.message : 'Backup download failed. Please try again.');
    } finally {
      setBackupLoading(false);
    }
  };

  const handleFileChange = useCallback(async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    setSelectedFileName(file.name);
    setRestorePhase({ kind: 'uploading' });
    try {
      const report = await validateRestore(file);
      setRestorePhase({ kind: 'conflict_report', report, file });
    } catch (err) {
      setRestorePhase({ kind: 'error', message: err instanceof Error ? err.message : 'Failed to validate archive.' });
    }
    if (fileInputRef.current) fileInputRef.current.value = '';
  }, []);

  const handleConfirmRestore = async () => {
    setConfirmOpen(false);
    if (restorePhase.kind !== 'conflict_report') return;
    const { file, report } = restorePhase;
    setRestorePhase({ kind: 'applying', report });
    try {
      const result = await applyRestore(file);
      if (result.rolledBack) {
        setRestorePhase({ kind: 'error', message: result.errorMessage ?? 'Restore failed and was rolled back. Please verify your data manually.' });
      } else {
        setRestorePhase({ kind: 'success', result });
      }
    } catch (err) {
      setRestorePhase({ kind: 'error', message: err instanceof Error ? err.message : 'Restore failed. Please try again.' });
    }
  };

  const handleCancelRestore = () => {
    setConfirmOpen(false);
    setSelectedFileName(null);
    setRestorePhase({ kind: 'idle' });
  };

  const report = restorePhase.kind === 'conflict_report' || restorePhase.kind === 'applying' ? restorePhase.report : null;
  const applying = restorePhase.kind === 'applying';
  const total = report ? totalCount(report) : 0;
  const conflicts = report ? conflictCount(report) : 0;
  const showFileCard = restorePhase.kind === 'idle' || restorePhase.kind === 'uploading' || report !== null;

  const renderBackup = () => (
    <>
      {loadingLists && <p>Loading...</p>}
      {!loadingLists && !listsError && nothingAvailable && (
        <p className="empty-state">No commands or sequences exist yet. Create some content first.</p>
      )}
      {!loadingLists && !listsError && !nothingAvailable && (
        <>
          <FormSection title="What to include" id="backup-include">
            {commands.length > 0 && (
              <CheckboxList
                ariaLabel="Commands to include"
                title="Commands"
                items={commands.map((c) => ({ id: c.id, label: c.name }))}
                selected={selectedCommandIds}
                onChange={setSelectedCommandIds}
                disabled={backupLoading}
              />
            )}
            {sequences.length > 0 && (
              <CheckboxList
                ariaLabel="Sequences to include"
                title="Sequences"
                items={sequences.map((s) => ({ id: s.id, label: s.name }))}
                selected={selectedSequenceIds}
                onChange={setSelectedSequenceIds}
                disabled={backupLoading}
              />
            )}
          </FormSection>
          <FooterBar
            left={<span className="ui-muted">{selectedCount === 1 ? '1 item selected' : `${selectedCount} items selected`}</span>}
            right={(
              <Button
                variant="primary"
                icon="download"
                onClick={() => void handleDownloadBackup()}
                disabled={nothingSelected || backupLoading}
              >
                {backupLoading ? 'Generating backup…' : 'Download backup'}
              </Button>
            )}
          />
        </>
      )}
    </>
  );

  const renderRestore = () => (
    <>
      {showFileCard && (
        <FormSection title="1. Select a backup file" description="Select a backup file (.zip) to restore commands, sequences, and images." id="restore-select">
          <input
            ref={fileInputRef}
            type="file"
            accept=".zip"
            onChange={handleFileChange}
            style={{ display: 'none' }}
            data-testid="restore-file-input"
          />
          <div className="ui-capture-actions">
            <Button
              variant="secondary"
              icon="upload"
              onClick={() => fileInputRef.current?.click()}
              disabled={restorePhase.kind === 'uploading' || applying}
            >
              Select file…
            </Button>
            {selectedFileName && <span className="ui-mono" data-testid="restore-file-name">{selectedFileName}</span>}
          </div>
          {restorePhase.kind === 'uploading' && <p role="status">Checking the file for conflicts…</p>}
        </FormSection>
      )}

      {report && (
        <>
          <FormSection title="2. Check the content" id="restore-check">
            <p>
              {report.totalCommands} commands, {report.totalSequences} sequences, {report.totalImages} images
            </p>
            {report.hasConflicts ? (
              <div className="conflict-details">
                <p>These items exist and will be replaced:</p>
                {report.conflictingCommandNames.length > 0 && (
                  <>
                    <strong>Commands</strong>
                    <ul>{report.conflictingCommandNames.map(n => <li key={n}>{n}</li>)}</ul>
                  </>
                )}
                {report.conflictingSequenceNames.length > 0 && (
                  <>
                    <strong>Sequences</strong>
                    <ul>{report.conflictingSequenceNames.map(n => <li key={n}>{n}</li>)}</ul>
                  </>
                )}
                {report.conflictingImageIds.length > 0 && (
                  <>
                    <strong>Images</strong>
                    <ul>{report.conflictingImageIds.map(id => <li key={id}>{id}</li>)}</ul>
                  </>
                )}
              </div>
            ) : (
              <p>No conflicts.</p>
            )}
          </FormSection>
          <FooterBar
            left={<span className="ui-muted">{total} items · {conflicts} replaced</span>}
            right={(
              <>
                <Button variant="secondary" onClick={handleCancelRestore} disabled={applying}>Cancel</Button>
                <Button variant="primary" onClick={() => setConfirmOpen(true)} disabled={applying}>Restore</Button>
              </>
            )}
          />
        </>
      )}
    </>
  );

  return (
    <div className="backup-restore-page">
      <PageHeader title="Backup & Restore" />
      <SegmentedControl ariaLabel="Mode" options={MODE_OPTIONS} value={mode} onChange={setMode} />
      <div className="ui-message-area">
        {listsError && <div className="form-error" role="alert">{listsError}</div>}
        {backupError && mode === 'backup' && <div className="form-error" role="alert">{backupError}</div>}
        {mode === 'restore' && applying && <div className="form-hint" role="status">Restoring…</div>}
        {mode === 'restore' && restorePhase.kind === 'success' && (
          <div className="form-hint" role="status">
            <span>
              Restore complete: {restorePhase.result.restoredCommands} commands,{' '}
              {restorePhase.result.restoredSequences} sequences,{' '}
              {restorePhase.result.restoredImages} images restored.
            </span>{' '}
            <Button variant="secondary" onClick={handleCancelRestore}>Restore another file</Button>
          </div>
        )}
        {mode === 'restore' && restorePhase.kind === 'error' && (
          <div className="form-error" role="alert">
            <span>{restorePhase.message}</span>{' '}
            <Button variant="secondary" onClick={handleCancelRestore}>Try again</Button>
          </div>
        )}
      </div>
      <div className="ui-form">
        {mode === 'backup' ? renderBackup() : renderRestore()}
      </div>
      <ConfirmDialog
        open={confirmOpen}
        title={`Restore ${total} items?`}
        message={conflicts > 0 ? `${conflicts} items will be replaced. You cannot undo this.` : 'No item will be replaced.'}
        confirmText="Restore"
        danger={conflicts > 0}
        onConfirm={() => void handleConfirmRestore()}
        onCancel={() => setConfirmOpen(false)}
      />
    </div>
  );
};
