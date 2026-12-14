import React, { useEffect, useState } from 'react';
import { Button } from '../ui/Button';
import {
  precheckAccountJob,
  targetOf,
  type AccountBackup,
  type AccountConfirmation,
  type AccountEmulator,
  type PrecheckResult
} from '../../services/accountBackupsApi';
import { REPLACE_WARNING, blockingText, emulatorKey, emulatorLabel, newerVersionText, rootRestartText } from './accountText';

export type RestoreDialogProps = {
  backup: AccountBackup;
  emulators: AccountEmulator[];
  busy: boolean;
  onRestore: (target: AccountEmulator, confirmations: AccountConfirmation[]) => void;
  onBackUpFirst: (target: AccountEmulator, confirmations: AccountConfirmation[]) => void;
  onCancel: () => void;
};

/**
 * Feature 231, US2: the target selection and the warnings before a restore. The precheck tells which confirmations the
 * restore needs. The Restore button gives exactly these confirmations.
 */
export const RestoreDialog: React.FC<RestoreDialogProps> = ({ backup, emulators, busy, onRestore, onBackUpFirst, onCancel }) => {
  const [targetKey, setTargetKey] = useState('');
  const [precheck, setPrecheck] = useState<PrecheckResult | null>(null);
  const [checking, setChecking] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const target = emulators.find((e) => emulatorKey(e) === targetKey);

  useEffect(() => {
    setPrecheck(null);
    setError(null);
    if (!target) return undefined;
    let cancelled = false;
    setChecking(true);
    precheckAccountJob({ kind: 'restore', backupId: backup.id, ...targetOf(target) })
      .then((result) => { if (!cancelled) setPrecheck(result); })
      .catch((err: unknown) => { if (!cancelled) setError(err instanceof Error ? err.message : 'The check failed.'); })
      .finally(() => { if (!cancelled) setChecking(false); });
    return () => {
      cancelled = true;
    };
  }, [backup.id, target]);

  const needs = precheck?.needsConfirmation ?? [];
  const blocked = precheck?.blockingError ? blockingText(precheck.blockingError) : null;
  const canRestore = !!target && !!precheck && !blocked && !checking && !busy;

  return (
    <section className="ui-card-block account-backups-restore" role="dialog" aria-modal="false" aria-label={`Restore ${backup.name}`}>
      <h2 className="account-backups__title">Restore {backup.name}</h2>
      <p>{backup.gameName}, from {backup.sourceInstanceName}{backup.gameVersionName ? `, version ${backup.gameVersionName}` : ''}</p>
      <label className="account-backups__field">
        <span>Target emulator</span>
        <select aria-label="Target emulator" value={targetKey} onChange={(e) => setTargetKey(e.target.value)}>
          <option value="">Select an emulator</option>
          {emulators.map((e) => <option key={emulatorKey(e)} value={emulatorKey(e)}>{emulatorLabel(e)}</option>)}
        </select>
      </label>
      {checking && <p role="status">Checking the emulator…</p>}
      {error && <p className="error" role="alert">{error}</p>}
      {blocked && <p className="error" role="alert">{blocked}</p>}
      {precheck && !blocked && (
        <div className="account-backups-restore__warnings">
          {precheck.instanceStopped && <p>{precheck.instanceName} is stopped. GameBot starts it first.</p>}
          {needs.includes('replaceAccount') && <p className="account-backups__warning" role="note"><strong>{REPLACE_WARNING}</strong></p>}
          {needs.includes('newerVersion') && <p className="account-backups__warning" role="note">{newerVersionText(precheck)}</p>}
          {needs.includes('rootRestart') && <p className="account-backups__warning" role="note">{rootRestartText(precheck.instanceName)}</p>}
        </div>
      )}
      <div className="account-backups__buttons">
        {target && needs.includes('replaceAccount') && (
          <Button variant="secondary" disabled={!canRestore} onClick={() => onBackUpFirst(target, needs)}>Back up first</Button>
        )}
        <Button variant="primary" disabled={!canRestore} onClick={() => { if (target) onRestore(target, needs); }}>Restore</Button>
        <Button variant="secondary" onClick={onCancel}>Cancel</Button>
      </div>
    </section>
  );
};
