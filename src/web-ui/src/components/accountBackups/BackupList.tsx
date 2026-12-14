import React, { useState } from 'react';
import { Button } from '../ui/Button';
import type { AccountBackup, RestoreRecord } from '../../services/accountBackupsApi';
import { formatDate, reasonText } from './accountText';

export type BackupListProps = {
  backups: AccountBackup[];
  lastRestores: RestoreRecord[];
  error: string | null;
  gameFilter: string;
  onGameFilterChange: (value: string) => void;
  instanceFilter: string;
  onInstanceFilterChange: (value: string) => void;
  gameOptions: { id: string; name: string }[];
  instanceOptions: string[];
  busy: boolean;
  onRestore: (backup: AccountBackup) => void;
  onSave: (backup: AccountBackup, name: string, note: string) => void;
  onDelete: (backup: AccountBackup) => void;
  onDownload: (backup: AccountBackup) => void;
  onImport: (file: File) => void;
};

/** Feature 231: the list of the backups (a table on a desktop, cards on a phone), the filters, and the import. */
export const BackupList: React.FC<BackupListProps> = ({
  backups, lastRestores, error, gameFilter, onGameFilterChange, instanceFilter, onInstanceFilterChange, gameOptions, instanceOptions,
  busy, onRestore, onSave, onDelete, onDownload, onImport
}) => {
  const [editId, setEditId] = useState<string | null>(null);
  const [editName, setEditName] = useState('');
  const [editNote, setEditNote] = useState('');

  const startEdit = (b: AccountBackup) => {
    setEditId(b.id);
    setEditName(b.name);
    setEditNote(b.note ?? '');
  };

  return (
    <section className="ui-card-block account-backups-list" aria-label="Backups">
      <h2 className="account-backups__title">Backups</h2>
      <div className="account-backups__filters">
        <label className="account-backups__field">
          <span>Game</span>
          <select aria-label="Filter by game" value={gameFilter} onChange={(e) => onGameFilterChange(e.target.value)}>
            <option value="">All games</option>
            {gameOptions.map((g) => <option key={g.id} value={g.id}>{g.name}</option>)}
          </select>
        </label>
        <label className="account-backups__field">
          <span>Emulator</span>
          <select aria-label="Filter by emulator" value={instanceFilter} onChange={(e) => onInstanceFilterChange(e.target.value)}>
            <option value="">All emulators</option>
            {instanceOptions.map((name) => <option key={name} value={name}>{name}</option>)}
          </select>
        </label>
        <label className="account-backups__import ui-button ui-button--secondary">
          Import a backup file
          <input
            type="file"
            accept=".zip,application/zip"
            aria-label="Import a backup file"
            disabled={busy}
            onChange={(e) => {
              const file = e.target.files?.[0];
              e.target.value = '';
              if (file) onImport(file);
            }}
          />
        </label>
      </div>

      {error && <p className="error" role="alert">{error}</p>}
      {!error && backups.length === 0 && <p className="account-backups__empty">No backups.</p>}

      {lastRestores.length > 0 && (
        <ul className="account-backups-list__restores" aria-label="Last restores">
          {lastRestores.map((r) => (
            <li key={`${r.instanceName}|${r.packageName}`}>{r.instanceName}: {r.backupName} ({formatDate(r.restoredAtUtc)})</li>
          ))}
        </ul>
      )}

      <ul className="account-backups-list__items">
        {backups.map((b) => (
          <li key={b.id} className="account-backups-list__item" data-testid={`account-backup-${b.id}`}>
            {editId === b.id ? (
              <div className="account-backups-list__edit" role="group" aria-label={`Change ${b.name}`}>
                <label className="account-backups__field">
                  <span>Name</span>
                  <input type="text" aria-label="Name" value={editName} maxLength={100} onChange={(e) => setEditName(e.target.value)} />
                </label>
                <label className="account-backups__field">
                  <span>Note</span>
                  <textarea aria-label="Note" value={editNote} maxLength={1000} onChange={(e) => setEditNote(e.target.value)} />
                </label>
                <div className="account-backups__buttons">
                  <Button variant="primary" disabled={busy || editName.trim().length === 0} onClick={() => { onSave(b, editName, editNote); setEditId(null); }}>Save</Button>
                  <Button variant="secondary" onClick={() => setEditId(null)}>Cancel</Button>
                </div>
              </div>
            ) : (
              <>
                <div className="account-backups-list__main">
                  <strong className="account-backups-list__name">{b.name}</strong>
                  <span>{b.gameName}</span>
                  <span>{b.sourceInstanceName}</span>
                  <span>{formatDate(b.createdAtUtc)}</span>
                  {b.gameVersionName && <span>Version {b.gameVersionName}</span>}
                  <span>{reasonText(b)}</span>
                </div>
                {b.note && <p className="account-backups-list__note">{b.note}</p>}
                <div className="account-backups__buttons">
                  <Button variant="primary" disabled={busy} onClick={() => onRestore(b)} ariaLabel={`Restore ${b.name}`}>Restore</Button>
                  <Button variant="secondary" disabled={busy} onClick={() => startEdit(b)} ariaLabel={`Change ${b.name}`}>Change</Button>
                  <Button variant="secondary" disabled={busy} onClick={() => onDownload(b)} ariaLabel={`Download ${b.name}`}>Download</Button>
                  <Button variant="danger-outline" disabled={busy} onClick={() => onDelete(b)} ariaLabel={`Delete ${b.name}`}>Delete</Button>
                </div>
              </>
            )}
          </li>
        ))}
      </ul>
    </section>
  );
};
