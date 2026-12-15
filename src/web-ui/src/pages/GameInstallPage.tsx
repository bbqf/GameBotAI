import React, { useCallback, useEffect, useState } from 'react';
import { Button } from '../components/ui/Button';
import { PageHeader } from '../components/ui/PageHeader';
import { AdvancedPanel } from '../components/gameInstall/AdvancedPanel';
import { GamepackOffer } from '../components/gameInstall/GamepackOffer';
import { InstallHistory } from '../components/gameInstall/InstallHistory';
import { InstallResult } from '../components/gameInstall/InstallResult';
import { RiskWarning } from '../components/gameInstall/RiskWarning';
import { SignInStep } from '../components/gameInstall/SignInStep';
import { WizardStart, emulatorKey, parseTimeout } from '../components/gameInstall/WizardStart';
import { canUpdate, statusLines, summaryText } from '../components/gameInstall/installText';
import { useLayoutMode } from '../hooks/useLayoutMode';
import { usePolling } from '../hooks/usePolling';
import { listGames, type GameDto } from '../services/games';
import {
  InstallApiError,
  acceptInstallRisk,
  answerGamepackOffer,
  cancelInstallRun,
  getInstallRun,
  getInstallStatus,
  listInstallEmulators,
  listInstalls,
  startInstall,
  type EmulatorInstance,
  type EmulatorList,
  type InstallJob,
  type InstallRunView,
  type InstallSourceType,
  type InstallStatus,
  type StartInstallRequest
} from '../services/gameInstallApi';
import './GameInstallPage.css';

export const GAME_INSTALL_AREA_PATH = '/game-install';
export const GAME_INSTALL_POLL_INTERVAL_MS = 2000;
const HISTORY_LIMIT = 20;

type PageError = { message: string; fixSteps: string[] };

const toPageError = (err: unknown, fallback: string): PageError => {
  if (err instanceof InstallApiError) return { message: err.message, fixSteps: err.fixSteps };
  return { message: err instanceof Error ? err.message : fallback, fixSteps: [] };
};

const gameIdFromAddress = (): string => new URLSearchParams(window.location.search).get('gameId') ?? '';

/** Feature 234: the Emulators page can open this page with an instance (the instanceIndex address parameter). */
export const instanceIndexFromAddress = (): number | null => {
  const text = new URLSearchParams(window.location.search).get('instanceIndex');
  if (text === null || !/^\d+$/.test(text)) return null;
  return Number(text);
};

/** The request body for the selected emulators: the LDPlayer indexes, or the serials. */
export const targetsOf = (selected: EmulatorInstance[]): Pick<StartInstallRequest, 'instanceIndexes' | 'deviceSerials'> => (
  selected.every((item) => item.index != null)
    ? { instanceIndexes: selected.map((item) => item.index as number) }
    : { deviceSerials: selected.map((item) => item.deviceSerial) }
);

/** Feature 230: the Game install page (Settings > Game install, or More > Game install). */
export const GameInstallPage: React.FC = () => {
  const phone = useLayoutMode() === 'phone';
  const [games, setGames] = useState<GameDto[]>([]);
  const [gameId, setGameId] = useState<string>(gameIdFromAddress());
  const [emulators, setEmulators] = useState<EmulatorList | null>(null);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [status, setStatus] = useState<string[]>([]);
  const [statusInfo, setStatusInfo] = useState<InstallStatus | null>(null);
  const [deciding, setDeciding] = useState(false);
  const [advancedOpen, setAdvancedOpen] = useState(false);
  const [error, setError] = useState<PageError | null>(null);
  const [notSupported, setNotSupported] = useState(false);
  const [starting, setStarting] = useState(false);
  const [timeoutText, setTimeoutText] = useState('30');
  const [run, setRun] = useState<InstallRunView | null>(null);
  const [history, setHistory] = useState<InstallJob[]>([]);
  const [historyError, setHistoryError] = useState<string | null>(null);

  const loadHistory = useCallback(async () => {
    try {
      setHistory(await listInstalls({ limit: HISTORY_LIMIT }));
      setHistoryError(null);
    } catch (err) {
      setHistoryError(toPageError(err, 'The last installs could not be loaded.').message);
    }
  }, []);

  const loadEmulators = useCallback(async () => {
    setEmulators(null);
    try {
      const list = await listInstallEmulators();
      setEmulators(list);
      setSelected((current) => {
        const keys = new Set(list.items.map(emulatorKey));
        const kept = new Set([...current].filter((key) => keys.has(key)));
        // The instanceIndex address parameter selects an emulator. With only one emulator, the wizard selects it.
        const wanted = instanceIndexFromAddress();
        const fromAddress = wanted === null ? undefined : list.items.find((item) => item.index === wanted);
        if (kept.size === 0 && fromAddress) kept.add(emulatorKey(fromAddress));
        else if (kept.size === 0 && list.items.length === 1) kept.add(emulatorKey(list.items[0]));
        return kept;
      });
    } catch (err) {
      if (err instanceof InstallApiError && err.code === 'not_supported') setNotSupported(true);
      else setError(toPageError(err, 'The emulators could not be loaded.'));
      setEmulators({ ldPlayerFound: false, items: [] });
    }
  }, []);

  useEffect(() => {
    let cancelled = false;
    listGames()
      .then((list) => {
        if (cancelled) return;
        setGames(list);
        // With only one game, the wizard selects it. The gameId address parameter selects a game too.
        setGameId((current) => (current && list.some((g) => g.id === current) ? current : list.length === 1 ? list[0].id : ''));
      })
      .catch((err) => {
        if (!cancelled) setError(toPageError(err, 'The games could not be loaded.'));
      });
    void loadEmulators();
    void loadHistory();
    return () => {
      cancelled = true;
    };
  }, [loadEmulators, loadHistory]);

  // The status of one selected emulator, in simple words.
  useEffect(() => {
    const items = emulators?.items ?? [];
    const one = selected.size === 1 ? items.find((item) => selected.has(emulatorKey(item))) : undefined;
    if (!gameId || !one) {
      setStatus([]);
      setStatusInfo(null);
      return undefined;
    }
    let cancelled = false;
    getInstallStatus(gameId, one.index != null ? { instanceIndex: one.index } : { deviceSerial: one.deviceSerial })
      .then((s) => {
        if (cancelled) return;
        setStatus(statusLines(s));
        setStatusInfo(s);
      })
      .catch(() => {
        if (cancelled) return;
        setStatus([]);
        setStatusInfo(null);
      });
    return () => {
      cancelled = true;
    };
  }, [gameId, selected, emulators]);

  const running = run?.run.state === 'running';

  const pollRun = useCallback(async () => {
    const id = run?.run.id;
    if (!id) return;
    try {
      const next = await getInstallRun(id);
      if (!next?.run) return;
      setRun(next);
      if (next.run.state !== 'running') void loadHistory();
    } catch {
      // Keep the last state. The next poll tries again.
    }
  }, [run?.run.id, loadHistory]);

  usePolling(() => { void pollRun(); }, { intervalMs: GAME_INSTALL_POLL_INTERVAL_MS, enabled: running });

  const start = async (targets: EmulatorInstance[], sourceType: InstallSourceType = 'googlePlay', extra: Pick<StartInstallRequest, 'fileNames' | 'savedSourceId'> = {}) => {
    if (!gameId || targets.length === 0) return;
    setError(null);
    setStarting(true);
    try {
      const timeout = sourceType === 'googlePlay' ? { timeoutMinutes: parseTimeout(timeoutText) ?? 30 } : {};
      setRun(await startInstall({ gameId, sourceType, ...timeout, ...extra, ...targetsOf(targets) }));
    } catch (err) {
      if (err instanceof InstallApiError && err.code === 'install_in_progress' && err.runId) {
        try {
          setRun(await getInstallRun(err.runId));
        } catch {
          // Show the error below.
        }
      }
      setError(toPageError(err, 'The install did not start.'));
    } finally {
      setStarting(false);
    }
  };

  const selectedItems = (emulators?.items ?? []).filter((item) => selected.has(emulatorKey(item)));

  // The same source and the same files or saved source as the job.
  const sameSource = (j: InstallJob): Pick<StartInstallRequest, 'fileNames' | 'savedSourceId'> => (
    j.sourceType === 'local' ? { fileNames: j.fileNames } : j.sourceType === 'savedSource' && j.savedSourceId ? { savedSourceId: j.savedSourceId } : {}
  );

  const retryFailed = () => {
    if (!run) return;
    const failed = run.jobs.filter((j) => j.state !== 'installed' && j.state !== 'alreadyCurrent');
    const failedSerials = new Set(failed.map((j) => j.deviceSerial));
    const targets = (emulators?.items ?? []).filter((item) => failedSerials.has(item.deviceSerial));
    void start(targets, run.run.sourceType, failed[0] ? sameSource(failed[0]) : {});
  };

  const ACTION_SOURCES: Record<string, InstallSourceType | undefined> = {
    installWithoutGoogle: 'apkPure',
    installFromGooglePlay: 'googlePlay'
  };

  const onAction = (action: string, job: InstallJob) => {
    if (action === 'openAdvanced') {
      setAdvancedOpen(true);
      return;
    }
    const sourceType = action === 'tryAgain' ? job.sourceType : ACTION_SOURCES[action];
    if (!sourceType) return;
    const target = (emulators?.items ?? []).find((item) => item.deviceSerial === job.deviceSerial);
    if (target) void start([target], sourceType, action === 'tryAgain' ? sameSource(job) : {});
  };

  const isActionEnabled = (action: string) => action === 'tryAgain' || action === 'openAdvanced' || ACTION_SOURCES[action] !== undefined;

  const decide = async (call: () => Promise<unknown>, fallback: string) => {
    setDeciding(true);
    try {
      await call();
      await pollRun();
    } catch (err) {
      setError(toPageError(err, fallback));
    } finally {
      setDeciding(false);
    }
  };

  // FR-023: Update installs the newest file in the same way as the last install.
  const update = () => {
    if (statusInfo?.installSource === 'apkPure') void start(selectedItems, 'apkPure');
    else setAdvancedOpen(true);
  };

  async function cancelRun() {
    if (!run) return;
    try {
      await cancelInstallRun(run.run.id);
      void pollRun();
    } catch (err) {
      setError(toPageError(err, 'The install could not be cancelled.'));
    }
  }

  const signInJob = running ? run?.jobs.find((j) => j.state === 'waitingForSignIn') : undefined;
  const riskJob = running ? run?.jobs.find((j) => j.state === 'awaitingRiskDecision') : undefined;
  const offerJob = running ? run?.jobs.find((j) => j.state === 'awaitingGamepackDecision') : undefined;
  const hasFailed = run !== null && !running && (run.run.summary.failed > 0 || run.run.summary.cancelled > 0);

  return (
    <div className="game-install">
      {!phone && <PageHeader title="Game install" />}

      <div className="game-install__content">
        {notSupported && (
          <p className="error" role="alert">
            GameBot cannot install games on this computer. The install needs Windows and the emulator connection.
          </p>
        )}
        {error && (
          <div role="alert" className="game-install__error">
            <p className="error">{error.message}</p>
            {error.fixSteps.length > 0 && <ol>{error.fixSteps.map((step) => <li key={step}>{step}</li>)}</ol>}
          </div>
        )}

        {!notSupported && (
          <WizardStart
            games={games}
            gameId={gameId}
            onGameChange={setGameId}
            emulators={emulators}
            selected={selected}
            onSelectedChange={setSelected}
            statusLines={status}
            onStart={() => { void start(selectedItems); }}
            onRefresh={() => { void loadEmulators(); }}
            starting={starting}
            disabled={running}
            timeoutText={timeoutText}
            onTimeoutChange={setTimeoutText}
            onStartWithoutGoogle={() => { void start(selectedItems, 'apkPure'); }}
            onUpdate={canUpdate(statusInfo) ? update : undefined}
          />
        )}

        {!notSupported && (
          <AdvancedPanel
            open={advancedOpen}
            onOpenChange={setAdvancedOpen}
            packageName={games.find((g) => g.id === gameId)?.packageName ?? ''}
            canStart={!running && !starting && !!gameId && selectedItems.length > 0}
            onStartLocal={(fileNames) => { void start(selectedItems, 'local', { fileNames }); }}
            onStartSaved={(savedSourceId) => { void start(selectedItems, 'savedSource', { savedSourceId }); }}
          />
        )}

        {signInJob && <SignInStep job={signInJob} />}
        {offerJob && (
          <GamepackOffer
            job={offerJob}
            busy={deciding}
            onAnswer={(getGamepack) => { void decide(() => answerGamepackOffer(offerJob.id, getGamepack), 'The answer could not be sent.'); }}
          />
        )}
        {riskJob && (
          <RiskWarning
            key={riskJob.id}
            job={riskJob}
            busy={deciding}
            onAccept={() => { void decide(() => acceptInstallRisk(riskJob.id), 'The answer could not be sent.'); }}
            onCancel={() => { void cancelRun(); }}
          />
        )}

        {run && (
          <section className="ui-card-block game-install-run" aria-label="Install progress">
            <h2 className="game-install__title">{running ? 'Installing' : 'Result'}</h2>
            {!running && <p role="status" className="game-install-run__summary">{summaryText(run.run.summary)}</p>}
            <div className="game-install-run__jobs">
              {run.jobs.map((job) => (
                <InstallResult key={job.id} job={job} showTarget={run.jobs.length > 1} onAction={run.jobs.length === 1 ? onAction : undefined} isActionEnabled={isActionEnabled} />
              ))}
            </div>
            <div className="game-install__buttons">
              {running && <Button variant="danger-outline" onClick={() => { void cancelRun(); }}>Cancel</Button>}
              {hasFailed && run.jobs.length > 1 && <Button variant="primary" onClick={retryFailed}>Try again</Button>}
              {!running && <Button variant="secondary" onClick={() => setRun(null)}>Close</Button>}
            </div>
          </section>
        )}

        <InstallHistory jobs={history} error={historyError} />
      </div>
    </div>
  );
};
