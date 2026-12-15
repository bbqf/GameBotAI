import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Button } from '../components/ui/Button';
import { ConfirmDialog } from '../components/ui/ConfirmDialog';
import { PageHeader } from '../components/ui/PageHeader';
import { BackupForm } from '../components/accountBackups/BackupForm';
import { BackupList } from '../components/accountBackups/BackupList';
import { ConfirmRootRestart } from '../components/accountBackups/ConfirmRootRestart';
import { RestoreDialog } from '../components/accountBackups/RestoreDialog';
import { DOWNLOAD_WARNING, blockingText, emulatorKey, resultText } from '../components/accountBackups/accountText';
import { useLayoutMode } from '../hooks/useLayoutMode';
import { usePolling } from '../hooks/usePolling';
import { listGames, type GameDto } from '../services/games';
import {
  AccountApiError,
  cancelAccountJob,
  deleteAccountBackup,
  downloadAccountBackup,
  getAccountJob,
  importAccountBackup,
  isAccountJobEnded,
  listAccountBackups,
  listAccountDeclarations,
  listAccountEmulators,
  precheckAccountJob,
  startAccountBackup,
  startAccountRestore,
  targetOf,
  updateAccountBackup,
  type AccountBackup,
  type AccountConfirmation,
  type AccountDataDeclaration,
  type AccountEmulator,
  type AccountJob,
  type RestoreRecord
} from '../services/accountBackupsApi';
import './AccountBackupsPage.css';

export const ACCOUNT_BACKUPS_AREA_PATH = '/account-backups';
export const ACCOUNT_JOB_POLL_INTERVAL_MS = 1000;

type PageError = { message: string; fixSteps: string[] };

const toPageError = (err: unknown, fallback: string): PageError => {
  if (err instanceof AccountApiError) return { message: err.message, fixSteps: err.fixSteps };
  return { message: err instanceof Error ? err.message : fallback, fixSteps: [] };
};

const gameIdFromAddress = (): string => new URLSearchParams(window.location.search).get('gameId') ?? '';

/** A restore that waits for a "Back up first" backup to end. */
type PendingRestore = { backup: AccountBackup; target: AccountEmulator; confirmations: AccountConfirmation[] };

/** A backup that waits for the root confirmation. */
type PendingBackup = { target: AccountEmulator; then?: PendingRestore };

/** Feature 231: the Account backups page (Settings > Account backups, or More > Account backups). */
export const AccountBackupsPage: React.FC = () => {
  const phone = useLayoutMode() === 'phone';
  const [games, setGames] = useState<GameDto[]>([]);
  const [declarations, setDeclarations] = useState<AccountDataDeclaration[]>([]);
  const [gameId, setGameId] = useState(gameIdFromAddress());
  const [emulators, setEmulators] = useState<AccountEmulator[] | null>(null);
  const [emulatorSel, setEmulatorSel] = useState('');
  const [name, setName] = useState('');
  const [backups, setBackups] = useState<AccountBackup[]>([]);
  const [lastRestores, setLastRestores] = useState<RestoreRecord[]>([]);
  const [listError, setListError] = useState<string | null>(null);
  const [gameFilter, setGameFilter] = useState(gameIdFromAddress());
  const [instanceFilter, setInstanceFilter] = useState('');
  const [error, setError] = useState<PageError | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [notSupported, setNotSupported] = useState(false);
  const [job, setJob] = useState<AccountJob | null>(null);
  const [starting, setStarting] = useState(false);
  const [rootAsk, setRootAsk] = useState<PendingBackup | null>(null);
  const [restoreOf, setRestoreOf] = useState<AccountBackup | null>(null);
  const [afterBackup, setAfterBackup] = useState<PendingRestore | null>(null);
  const [deleteOf, setDeleteOf] = useState<AccountBackup | null>(null);
  const [downloadOf, setDownloadOf] = useState<AccountBackup | null>(null);

  const running = job !== null && !isAccountJobEnded(job.state);
  const busy = running || starting;

  // The progress and the errors are at the top of the page, and the Restore buttons are low in the list.
  // Scroll them into view, or the operator does not see that something happened.
  const jobRef = useRef<HTMLElement>(null);
  const errorRef = useRef<HTMLDivElement>(null);
  const jobId = job?.id;
  useEffect(() => {
    if (jobId) jobRef.current?.scrollIntoView?.({ block: 'nearest', behavior: 'smooth' });
  }, [jobId]);
  useEffect(() => {
    if (error) errorRef.current?.scrollIntoView?.({ block: 'nearest', behavior: 'smooth' });
  }, [error]);

  const loadBackups = useCallback(async () => {
    try {
      const list = await listAccountBackups({ gameId: gameFilter || undefined, instanceName: instanceFilter || undefined });
      setBackups(list.items);
      setLastRestores(list.lastRestores);
      setListError(null);
    } catch (err) {
      setListError(toPageError(err, 'The backups could not be loaded.').message);
    }
  }, [gameFilter, instanceFilter]);

  const loadEmulators = useCallback(async () => {
    setEmulators(null);
    try {
      const list = await listAccountEmulators();
      setEmulators(list.items);
      setEmulatorSel((current) => (list.items.some((e) => emulatorKey(e) === current) ? current : list.items.length === 1 ? emulatorKey(list.items[0]) : ''));
    } catch (err) {
      if (err instanceof AccountApiError && err.code === 'not_supported') setNotSupported(true);
      else setError(toPageError(err, 'The emulators could not be loaded.'));
      setEmulators([]);
    }
  }, []);

  useEffect(() => {
    let cancelled = false;
    listGames()
      .then((list) => {
        if (cancelled) return;
        setGames(list);
        setGameId((current) => (current && list.some((g) => g.id === current) ? current : list.length === 1 ? list[0].id : ''));
      })
      .catch((err) => { if (!cancelled) setError(toPageError(err, 'The games could not be loaded.')); });
    listAccountDeclarations()
      .then((list) => { if (!cancelled) setDeclarations(list); })
      .catch(() => { /* The form shows the reason "GameBot does not know how to back up this game." */ });
    void loadEmulators();
    return () => {
      cancelled = true;
    };
  }, [loadEmulators]);

  useEffect(() => { void loadBackups(); }, [loadBackups]);

  /** FR-013: the reason why GameBot cannot back up the game, or null. */
  const unsupportedReason = useCallback((game: GameDto): string | null => {
    if (!game.packageName) return 'Set the package name of the game first.';
    if (!declarations.some((d) => d.packageName === game.packageName)) return 'GameBot does not know how to back up this game.';
    return null;
  }, [declarations]);

  const startRestore = useCallback(async (pending: PendingRestore) => {
    setStarting(true);
    try {
      setJob(await startAccountRestore({ backupId: pending.backup.id, confirmations: pending.confirmations, ...targetOf(pending.target) }));
    } catch (err) {
      setError(toPageError(err, 'The restore did not start.'));
    } finally {
      setStarting(false);
    }
  }, []);

  const pollJob = useCallback(async () => {
    if (!job) return;
    try {
      const next = await getAccountJob(job.id);
      setJob(next);
      if (isAccountJobEnded(next.state)) {
        void loadBackups();
        if (afterBackup) {
          const pending = afterBackup;
          setAfterBackup(null);
          // "Back up first": the restore continues only after a good backup of the target.
          if (next.state === 'done') void startRestore(pending);
        }
      }
    } catch {
      // Keep the last state. The next poll tries again.
    }
  }, [job, afterBackup, loadBackups, startRestore]);

  usePolling(() => { void pollJob(); }, { intervalMs: ACCOUNT_JOB_POLL_INTERVAL_MS, enabled: running });

  const runBackup = async (target: AccountEmulator, confirmations: AccountConfirmation[], then?: PendingRestore, game?: GameDto) => {
    const id = game?.id ?? gameId;
    setStarting(true);
    try {
      const started = await startAccountBackup({ gameId: id, name: then ? undefined : name.trim() || undefined, confirmations, ...targetOf(target) });
      setJob(started);
      if (then) setAfterBackup(then);
      if (!then) setName('');
    } catch (err) {
      setError(toPageError(err, 'The backup did not start.'));
    } finally {
      setStarting(false);
    }
  };

  /** US1: the precheck, the root confirmation when it is necessary, and the start. */
  const backUp = async (target: AccountEmulator, then?: PendingRestore) => {
    setError(null);
    setNotice(null);
    const game = then ? games.find((g) => g.packageName === then.backup.packageName) : games.find((g) => g.id === gameId);
    if (!game) {
      setError({ message: 'GameBot cannot find the game of this backup on the Games page.', fixSteps: [] });
      return;
    }
    setStarting(true);
    try {
      const precheck = await precheckAccountJob({ kind: 'backup', gameId: game.id, ...targetOf(target) });
      if (precheck.blockingError) {
        setError({ message: blockingText(precheck.blockingError), fixSteps: [] });
        return;
      }
      if (precheck.needsConfirmation.includes('rootRestart')) {
        setRootAsk({ target, then });
        return;
      }
    } catch (err) {
      setError(toPageError(err, 'The emulator could not be checked.'));
      return;
    } finally {
      setStarting(false);
    }
    await runBackup(target, [], then, game);
  };

  const selectedEmulator = (emulators ?? []).find((e) => emulatorKey(e) === emulatorSel);

  const onSave = async (backup: AccountBackup, newName: string, note: string) => {
    try {
      await updateAccountBackup(backup.id, { name: newName.trim(), note: note.trim() ? note.trim() : null });
      void loadBackups();
    } catch (err) {
      setError(toPageError(err, 'The backup could not be changed.'));
    }
  };

  const onDelete = async () => {
    const backup = deleteOf;
    setDeleteOf(null);
    if (!backup) return;
    try {
      await deleteAccountBackup(backup.id);
      setNotice(`Deleted: ${backup.name}`);
      void loadBackups();
    } catch (err) {
      setError(toPageError(err, 'The backup could not be deleted.'));
    }
  };

  const onDownload = async () => {
    const backup = downloadOf;
    setDownloadOf(null);
    if (!backup) return;
    try {
      await downloadAccountBackup(backup.id);
    } catch (err) {
      setError(toPageError(err, 'The backup could not be downloaded.'));
    }
  };

  const onImport = async (file: File) => {
    setError(null);
    try {
      const backup = await importAccountBackup(file);
      setNotice(`Imported: ${backup.name}`);
      void loadBackups();
    } catch (err) {
      setError(toPageError(err, 'The file could not be imported.'));
    }
  };

  const instanceOptions = useMemo(() => {
    const names = new Set<string>((emulators ?? []).map((e) => e.name));
    backups.forEach((b) => names.add(b.sourceInstanceName));
    return [...names].sort((a, b) => a.localeCompare(b));
  }, [emulators, backups]);

  const rootTarget = rootAsk?.target;

  return (
    <div className="account-backups">
      {!phone && <PageHeader title="Account backups" />}
      <div className="account-backups__content">
        {notSupported && (
          <p className="error" role="alert">
            GameBot cannot back up game accounts on this computer. The backup needs Windows and the emulator connection.
          </p>
        )}
        {error && (
          <div ref={errorRef} role="alert" className="account-backups__error">
            <p className="error">{error.message}</p>
            {error.fixSteps.length > 0 && <ol>{error.fixSteps.map((step) => <li key={step}>{step}</li>)}</ol>}
          </div>
        )}
        {notice && <p role="status" className="account-backups__notice">{notice}</p>}

        {!notSupported && (
          <BackupForm
            games={games}
            supported={unsupportedReason}
            gameId={gameId}
            onGameChange={setGameId}
            emulators={emulators}
            emulator={emulatorSel}
            onEmulatorChange={setEmulatorSel}
            name={name}
            onNameChange={setName}
            onBackup={() => { if (selectedEmulator) void backUp(selectedEmulator); }}
            onRefresh={() => { void loadEmulators(); }}
            busy={busy}
          />
        )}

        {job && (
          <section ref={jobRef} className="ui-card-block account-backups-job" aria-label={job.kind === 'backup' ? 'Backup progress' : 'Restore progress'}>
            <h2 className="account-backups__title">{job.kind === 'backup' ? 'Backup' : 'Restore'}: {job.instanceName}</h2>
            {running && <p role="status">{job.stateText || job.state}</p>}
            {!running && (
              <div className={job.state === 'done' ? 'account-backups-job__done' : 'account-backups-job__failed'}>
                <p role="status">{resultText(job)}</p>
                {job.state !== 'done' && job.fixSteps.length > 0 && <ol>{job.fixSteps.map((s) => <li key={s}>{s}</li>)}</ol>}
              </div>
            )}
            {!running && job.details && (
              <details className="account-backups-job__details">
                <summary>Details</summary>
                <p className="account-backups-job__text">{job.errorCode ? `${job.errorCode}: ` : ''}{job.details}</p>
              </details>
            )}
            <div className="account-backups__buttons">
              {running && <Button variant="danger-outline" onClick={() => { void cancelAccountJob(job.id).catch((err) => setError(toPageError(err, 'The operation could not be cancelled.'))); }}>Cancel</Button>}
              {!running && <Button variant="secondary" onClick={() => setJob(null)}>Close</Button>}
            </div>
          </section>
        )}

        {restoreOf && (
          <RestoreDialog
            backup={restoreOf}
            emulators={emulators ?? []}
            busy={busy}
            onCancel={() => setRestoreOf(null)}
            onRestore={(target, confirmations) => {
              const backup = restoreOf;
              setRestoreOf(null);
              setError(null);
              setNotice(null);
              void startRestore({ backup, target, confirmations });
            }}
            onBackUpFirst={(target, confirmations) => {
              const backup = restoreOf;
              setRestoreOf(null);
              void backUp(target, { backup, target, confirmations });
            }}
          />
        )}

        <BackupList
          backups={backups}
          lastRestores={lastRestores}
          error={listError}
          gameFilter={gameFilter}
          onGameFilterChange={setGameFilter}
          instanceFilter={instanceFilter}
          onInstanceFilterChange={setInstanceFilter}
          gameOptions={games.map((g) => ({ id: g.id, name: g.name }))}
          instanceOptions={instanceOptions}
          busy={busy}
          onRestore={(b) => { setError(null); setRestoreOf(b); }}
          onSave={(b, n, note) => { void onSave(b, n, note); }}
          onDelete={setDeleteOf}
          onDownload={setDownloadOf}
          onImport={(file) => { void onImport(file); }}
        />
      </div>

      <ConfirmRootRestart
        instanceName={rootTarget ? rootTarget.name : null}
        onCancel={() => setRootAsk(null)}
        onContinue={() => {
          const ask = rootAsk;
          setRootAsk(null);
          if (ask) void runBackup(ask.target, ['rootRestart'], ask.then, ask.then ? games.find((g) => g.packageName === ask.then?.backup.packageName) : undefined);
        }}
      />
      <ConfirmDialog
        open={deleteOf !== null}
        title="Delete the backup"
        message={`Delete the backup "${deleteOf?.name ?? ''}"? You cannot undo this.`}
        confirmText="Delete"
        danger
        onConfirm={() => { void onDelete(); }}
        onCancel={() => setDeleteOf(null)}
      />
      <ConfirmDialog
        open={downloadOf !== null}
        title="Download the backup"
        message={DOWNLOAD_WARNING}
        confirmText="Download"
        onConfirm={() => { void onDownload(); }}
        onCancel={() => setDownloadOf(null)}
      />
    </div>
  );
};
