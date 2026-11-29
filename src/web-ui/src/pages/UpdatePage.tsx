import React, { useCallback, useEffect, useRef, useState } from 'react';
import {
  UpdateAttempt,
  UpdateCheckResult,
  UpdateStatus,
  UpdateApiError,
  checkForUpdate,
  getUpdateStatus,
  installUpdate
} from '../services/update';
import { reloadPage } from '../lib/reload';
import { useLayoutMode } from '../hooks/useLayoutMode';
import { Button } from '../components/ui/Button';
import { ConfirmDialog } from '../components/ui/ConfirmDialog';
import { FooterBar } from '../components/ui/FooterBar';
import { PageHeader } from '../components/ui/PageHeader';
import { StatusChip } from '../components/ui/StatusChip';
import { parseReleaseNotes, updateStatusChip } from './settingsText';
import './SettingsPages.css';

export const UPDATE_AREA_PATH = '/update';
export const UPDATE_POLL_INTERVAL_MS = 2000;

type Phase = 'idle' | 'checking' | 'confirming' | 'starting' | 'installing';

const stateText: Record<string, string> = {
  downloading: 'Downloading the update...',
  verifying: 'Checking the download...',
  installing: 'Installing the update...',
  restarting: 'Restarting GameBot...'
};

const messageOf = (err: unknown, fallback: string): string => (err instanceof Error ? err.message : fallback);
const hintOf = (err: unknown): string | null => (err instanceof UpdateApiError ? err.hint ?? null : null);

const FailureDetails: React.FC<{ attempt: UpdateAttempt }> = ({ attempt }) => (
  <div className="update-failure" role="alert">
    <p className="error">
      The update to {attempt.targetVersion} failed. The old version still works.
    </p>
    {attempt.errorCode && <p>Error code: {attempt.errorCode}</p>}
    {attempt.errorMessage && <p>{attempt.errorMessage}</p>}
    {attempt.errorHint && <p>{attempt.errorHint}</p>}
    {attempt.msiexecExitCode != null && <p>Installer exit code: {attempt.msiexecExitCode}</p>}
    {attempt.logPath && <p>Installer log: {attempt.logPath}</p>}
  </div>
);

export const UpdatePage: React.FC = () => {
  const phone = useLayoutMode() === 'phone';
  const [status, setStatus] = useState<UpdateStatus | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [check, setCheck] = useState<UpdateCheckResult | null>(null);
  const [phase, setPhase] = useState<Phase>('idle');
  const [actionError, setActionError] = useState<{ message: string; hint: string | null } | null>(null);
  const [attempt, setAttempt] = useState<UpdateAttempt | null>(null);
  const [reconnecting, setReconnecting] = useState(false);
  const [result, setResult] = useState<UpdateAttempt | null>(null);
  const attemptIdRef = useRef<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    getUpdateStatus()
      .then((s) => {
        if (cancelled) return;
        setStatus(s);
        setCheck(s.lastCheck ?? null);
        if (s.lastResult) setResult(s.lastResult);
      })
      .catch((err) => {
        if (!cancelled) setLoadError(messageOf(err, 'The update state could not be loaded.'));
      });
    return () => {
      cancelled = true;
    };
  }, []);

  const handleCheck = async () => {
    setActionError(null);
    setPhase('checking');
    try {
      const next = await checkForUpdate();
      setCheck(next);
    } catch (err) {
      setActionError({ message: messageOf(err, 'The check failed.'), hint: hintOf(err) });
    } finally {
      setPhase('idle');
    }
  };

  const handleConfirmInstall = async () => {
    if (!check?.latestVersion) return;
    setActionError(null);
    setPhase('starting');
    try {
      const accepted = await installUpdate(check.latestVersion);
      attemptIdRef.current = accepted.attemptId;
      setResult(null);
      setAttempt(null);
      setReconnecting(false);
      setPhase('installing');
    } catch (err) {
      setActionError({ message: messageOf(err, 'The update did not start.'), hint: hintOf(err) });
      setPhase('idle');
    }
  };

  const poll = useCallback(async () => {
    try {
      const next = await getUpdateStatus();
      setReconnecting(false);
      setStatus(next);
      const id = attemptIdRef.current;
      if (next.lastResult && next.lastResult.attemptId === id) {
        setResult(next.lastResult);
        setAttempt(null);
        setPhase('idle');
        // The new bot serves the new web UI. Reload the whole page so the browser loads it.
        if (next.lastResult.state === 'succeeded') reloadPage();
        return;
      }
      if (next.attempt && next.attempt.attemptId === id) {
        if (next.attempt.state === 'failed') {
          setResult(next.attempt);
          setAttempt(null);
          setPhase('idle');
          return;
        }
        setAttempt(next.attempt);
      }
    } catch {
      // The bot stops while it installs. Keep trying until it answers again.
      setReconnecting(true);
    }
  }, []);

  useEffect(() => {
    if (phase !== 'installing') return undefined;
    const timer = setInterval(() => {
      void poll();
    }, UPDATE_POLL_INTERVAL_MS);
    return () => clearInterval(timer);
  }, [phase, poll]);

  const installedVersion = status?.installedVersion ?? check?.installedVersion ?? '';
  const checking = phase === 'checking';
  const busy = phase !== 'idle';
  const working = phase === 'starting' || phase === 'installing';
  const canInstall = check?.status === 'updateAvailable' && status?.canInstallHere !== false;
  const showInstall = canInstall && !working;
  const notes = check?.notes?.trim() ? check.notes : null;
  const latestVersion = check?.latestVersion ?? '';
  const chip = updateStatusChip(check?.status, working);

  const progressText = reconnecting
    ? 'GameBot restarts. This page waits for it...'
    : stateText[attempt?.state ?? 'downloading'] ?? 'Working...';

  const checkButton = (text: string) => (
    <Button variant="secondary" icon={phone ? undefined : 'reload'} onClick={handleCheck} disabled={busy}>
      {checking ? 'Checking...' : text}
    </Button>
  );
  const installButton = (
    <Button variant="primary" icon={phone ? undefined : 'download'} onClick={() => setPhase('confirming')} disabled={busy}>
      {`Install ${latestVersion}`}
    </Button>
  );

  return (
    <div className="update-page">
      {!phone && (
        <PageHeader
          title="Update"
          actions={(
            <>
              {checkButton('Check for updates')}
              {showInstall && installButton}
            </>
          )}
        />
      )}

      <div className="update-content">
        <div className="ui-message-area">
          {loadError && <p className="error" role="alert">{loadError}</p>}
          {result && result.state === 'succeeded' && (
            <div className="update-success" role="status">
              <p>The update to {result.targetVersion} is done.</p>
              <Button variant="secondary" onClick={() => setResult(null)}>Close</Button>
            </div>
          )}
          {result && result.state === 'failed' && (
            <>
              <FailureDetails attempt={result} />
              <div><Button variant="secondary" onClick={() => setResult(null)}>Close</Button></div>
            </>
          )}
          {actionError && (
            <div role="alert">
              <p className="error">{actionError.message}</p>
              {actionError.hint && <p>{actionError.hint}</p>}
            </div>
          )}
          {working && (
            <p role="status" className="update-progress">
              {phase === 'starting' ? 'Starting the update...' : progressText}
            </p>
          )}
        </div>

        <section className="ui-card-block update-card" aria-label="Update status">
          <dl className="ui-kv">
            <div className="ui-kv__row">
              <dt className="ui-kv__label">Installed version</dt>
              <dd className="ui-kv__value">{installedVersion || '—'}</dd>
            </div>
            <div className="ui-kv__row">
              <dt className="ui-kv__label">Latest version</dt>
              <dd className="ui-kv__value">{latestVersion || '—'}</dd>
            </div>
            <div className="ui-kv__row">
              <dt className="ui-kv__label">Status</dt>
              <dd className="ui-kv__value">
                {chip ? <StatusChip state={chip.state} text={chip.text} /> : <span className="ui-muted">Not checked</span>}
              </dd>
            </div>
            <div className="ui-kv__row">
              <dt className="ui-kv__label">Last check</dt>
              <dd className="ui-kv__value">{check?.checkedAtUtc ? new Date(check.checkedAtUtc).toLocaleString() : '—'}</dd>
            </div>
          </dl>
        </section>

        {check?.status === 'checkFailed' && (
          <div role="alert">
            <p className="error">{check.error?.message ?? 'The check failed.'}</p>
            {check.error?.hint && <p>{check.error.hint}</p>}
          </div>
        )}

        {check?.status === 'updateAvailable' && status && !status.canInstallHere && status.installBlockedReason === 'notInstalled' && (
          <p className="ui-muted warning">Update works only for an installed bot.</p>
        )}

        {check?.status === 'updateAvailable' && notes && (
          <section className="ui-card-block update-card update-notes" aria-label="Release notes">
            <h3>{`What is new in ${latestVersion}`}</h3>
            {/* Plain text only. React escapes the text, so markup in the notes is never run. */}
            {parseReleaseNotes(notes).map((block, index) => (
              block.kind === 'list'
                ? <ul key={index}>{block.items.map((item, i) => <li key={i}>{item}</li>)}</ul>
                : <p key={index}>{block.text}</p>
            ))}
          </section>
        )}
      </div>

      {phone && (
        <FooterBar
          right={(
            <>
              {checkButton('Check')}
              {showInstall && installButton}
            </>
          )}
        />
      )}

      <ConfirmDialog
        open={phase === 'confirming'}
        title={`Install update ${latestVersion}?`}
        message="All active queues stop at once. Queues that resume on start begin again after the restart."
        confirmText="Stop queues and install"
        onConfirm={handleConfirmInstall}
        onCancel={() => setPhase('idle')}
      />
    </div>
  );
};
