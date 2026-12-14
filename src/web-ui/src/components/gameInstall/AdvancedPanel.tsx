import React, { useCallback, useEffect, useState } from 'react';
import { Button } from '../ui/Button';
import { CheckboxList } from '../ui/CheckboxList';
import { ConfirmDialog } from '../ui/ConfirmDialog';
import {
  InstallApiError,
  createInstallSource,
  deleteInstallSource,
  listInstallSources,
  listPackageFiles,
  updateInstallSource,
  type InstallSource,
  type InstallSourceInput,
  type PackageFolderEntry,
  type PackageFolderListing
} from '../../services/gameInstallApi';

type PanelError = { message: string; fixSteps: string[] };

const toPanelError = (err: unknown, fallback: string): PanelError =>
  err instanceof InstallApiError ? { message: err.message, fixSteps: err.fixSteps } : { message: err instanceof Error ? err.message : fallback, fixSteps: [] };

const sizeText = (bytes: number): string => `${(bytes / (1024 * 1024)).toFixed(1)} MB`;

const fileLabel = (file: PackageFolderEntry): string => {
  const parts = [file.fileName, sizeText(file.sizeBytes), new Date(file.modifiedAtUtc).toLocaleDateString()];
  if (file.packageName) parts.push(file.packageName + (file.versionName ? ` ${file.versionName}` : ''));
  if (file.readError) parts.push('GameBot cannot read this file');
  return parts.join(' · ');
};

const emptyForm = (packageName: string): InstallSourceInput => ({ name: '', downloadUrl: '', packageName, certificateSha256: '' });

export type AdvancedPanelProps = {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** The package name of the selected game. The new source form uses it. */
  packageName: string;
  /** False while an install runs, or when no game or emulator is selected. */
  canStart: boolean;
  onStartLocal: (fileNames: string[]) => void;
  onStartSaved: (sourceId: string) => void;
};

/** Feature 230 (US3, FR-040 to FR-052): the closed Advanced part with the package folder and the saved sources. */
export const AdvancedPanel: React.FC<AdvancedPanelProps> = ({ open, onOpenChange, packageName, canStart, onStartLocal, onStartSaved }) => {
  const [listing, setListing] = useState<PackageFolderListing | null>(null);
  const [folderError, setFolderError] = useState<PanelError | null>(null);
  const [files, setFiles] = useState<Set<string>>(new Set());
  const [sources, setSources] = useState<InstallSource[]>([]);
  const [sourceId, setSourceId] = useState('');
  const [form, setForm] = useState<InstallSourceInput | null>(null);
  const [editId, setEditId] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [toDelete, setToDelete] = useState<InstallSource | null>(null);
  const [busy, setBusy] = useState(false);

  const loadFiles = useCallback(async () => {
    setFolderError(null);
    try {
      const next = await listPackageFiles();
      setListing(next);
      setFiles((current) => new Set([...current].filter((name) => next.files.some((f) => f.fileName === name))));
    } catch (err) {
      setListing(null);
      setFolderError(toPanelError(err, 'The package folder could not be read.'));
    }
  }, []);

  const loadSources = useCallback(async () => {
    try {
      const next = await listInstallSources();
      setSources(next);
      setSourceId((current) => (next.some((s) => s.id === current) ? current : next[0]?.id ?? ''));
    } catch (err) {
      setFormError(toPanelError(err, 'The saved sources could not be loaded.').message);
    }
  }, []);

  useEffect(() => {
    if (!open) return;
    void loadFiles();
    void loadSources();
  }, [open, loadFiles, loadSources]);

  const saveSource = async () => {
    if (!form) return;
    setBusy(true);
    setFormError(null);
    try {
      const input = { ...form, certificateSha256: form.certificateSha256?.trim() ? form.certificateSha256.trim() : null };
      if (editId) await updateInstallSource(editId, input);
      else await createInstallSource(input);
      setForm(null);
      setEditId(null);
      await loadSources();
    } catch (err) {
      setFormError(toPanelError(err, 'The source could not be saved.').message);
    } finally {
      setBusy(false);
    }
  };

  const confirmDelete = async () => {
    if (!toDelete) return;
    setBusy(true);
    try {
      await deleteInstallSource(toDelete.id);
      setToDelete(null);
      await loadSources();
    } catch (err) {
      setFormError(toPanelError(err, 'The source could not be deleted.').message);
      setToDelete(null);
    } finally {
      setBusy(false);
    }
  };

  const field = (key: keyof InstallSourceInput, label: string, help?: string) => (
    <label className="game-install__field">
      <span>{label}</span>
      <input
        type="text"
        value={form?.[key] ?? ''}
        onChange={(e) => setForm((current) => (current ? { ...current, [key]: e.target.value } : current))}
        disabled={busy}
      />
      {help && <span className="ui-muted">{help}</span>}
    </label>
  );

  return (
    <details className="ui-card-block game-install-advanced" open={open} onToggle={(e) => onOpenChange((e.currentTarget as HTMLDetailsElement).open)}>
      <summary>Advanced</summary>

      <section aria-label="Package folder" className="game-install-advanced__part">
        <h3 className="game-install__title">Package folder</h3>
        {folderError && (
          <div role="alert">
            <p className="error">{folderError.message}</p>
            {folderError.fixSteps.length > 0 && <ol>{folderError.fixSteps.map((s) => <li key={s}>{s}</li>)}</ol>}
          </div>
        )}
        {listing && listing.files.length === 0 && (
          <p role="status">
            The package folder has no game files. Put the game files (.apk, .apkm, or .xapk) in the folder {listing.folder}. Then click Refresh.
          </p>
        )}
        {listing && listing.files.length > 0 && (
          <>
            <p className="ui-muted">Folder: {listing.folder}</p>
            <CheckboxList
              ariaLabel="Package files"
              title="Package files"
              items={listing.files.map((f) => ({ id: f.fileName, label: fileLabel(f) }))}
              selected={files}
              onChange={setFiles}
              testId="install-package-files"
            />
          </>
        )}
        <div className="game-install__buttons">
          <Button variant="primary" onClick={() => onStartLocal([...files])} disabled={!canStart || files.size === 0}>Start install</Button>
          <Button variant="secondary" icon="reload" ariaLabel="Refresh the package files" onClick={() => { void loadFiles(); }}>Refresh</Button>
        </div>
      </section>

      <section aria-label="Saved sources" className="game-install-advanced__part">
        <h3 className="game-install__title">Saved sources</h3>
        {formError && <p className="error" role="alert">{formError}</p>}
        {sources.length === 0 && <p className="ui-muted">There are no saved sources.</p>}
        {sources.length > 0 && (
          <>
            <label className="game-install__field">
              <span>Source</span>
              <select value={sourceId} onChange={(e) => setSourceId(e.target.value)} aria-label="Source">
                {sources.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
              </select>
            </label>
            <div className="game-install__buttons">
              <Button variant="primary" onClick={() => onStartSaved(sourceId)} disabled={!canStart || !sourceId}>Install from the source</Button>
            </div>
            <ul className="game-install-advanced__sources" aria-label="Saved source list">
              {sources.map((s) => (
                <li key={s.id} className="game-install-advanced__source">
                  <span className="game-install-advanced__source-text"><strong>{s.name}</strong> {s.downloadUrl}</span>
                  <span className="game-install__buttons">
                    <Button variant="secondary" ariaLabel={`Change ${s.name}`} onClick={() => {
                      setEditId(s.id);
                      setForm({ name: s.name, downloadUrl: s.downloadUrl, packageName: s.packageName, certificateSha256: s.certificateSha256 ?? '' });
                    }}>Change</Button>
                    <Button variant="danger-outline" ariaLabel={`Delete ${s.name}`} onClick={() => setToDelete(s)}>Delete</Button>
                  </span>
                </li>
              ))}
            </ul>
          </>
        )}

        {form ? (
          <div className="game-install-advanced__form" role="group" aria-label={editId ? 'Change the source' : 'Add a source'}>
            {field('name', 'Name')}
            {field('downloadUrl', 'Download address (https)')}
            {field('packageName', 'Android package name')}
            {field('certificateSha256', 'Certificate fingerprint (optional)', 'Copy the fingerprint from the result of a local install.')}
            <div className="game-install__buttons">
              <Button variant="primary" onClick={() => { void saveSource(); }} disabled={busy}>Save</Button>
              <Button variant="secondary" onClick={() => { setForm(null); setEditId(null); setFormError(null); }} disabled={busy}>Cancel</Button>
            </div>
          </div>
        ) : (
          <div className="game-install__buttons">
            <Button variant="secondary" icon="add" onClick={() => { setEditId(null); setForm(emptyForm(packageName)); }}>Add a source</Button>
          </div>
        )}
      </section>

      <ConfirmDialog
        open={toDelete !== null}
        title="Delete the source?"
        message={`GameBot deletes the saved source "${toDelete?.name ?? ''}". An install that uses it now continues.`}
        confirmText="Delete"
        danger
        busy={busy}
        onConfirm={() => { void confirmDelete(); }}
        onCancel={() => setToDelete(null)}
      />
    </details>
  );
};
