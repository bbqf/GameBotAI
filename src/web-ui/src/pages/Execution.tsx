import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { useGames } from '../services/useGames';
import { useAdbDevices } from '../services/useAdbDevices';
import { getRunningSessions, startSession, stopSession, RunningSessionDto } from '../services/sessionsApi';
import { listCommands, forceExecuteCommand, CommandDto } from '../services/commands';
import { listSequences, executeSequence, SequenceDto } from '../services/sequences';
import { ApiError } from '../lib/api';
import { RunDetails } from '../features/execution/RunDetails';
import { ParameterBindingForm } from '../components/parameters/ParameterBindingForm';
import type { ParameterBinding } from '../components/parameters/types';
import { PageHeader } from '../components/ui/PageHeader';
import { Button } from '../components/ui/Button';
import { IconButton } from '../components/ui/IconButton';
import { StatusChip, type ChipState } from '../components/ui/StatusChip';
import './SettingsPages.css';

export const EXECUTION_AREA_PATH = '/execution';
export const EXECUTION_LOGS_AREA_PATH = '/execution-logs';

export function formatCaptureRate(fps?: number | null): string {
  if (fps == null || fps <= 0) return '—';
  if (fps >= 1) return `${fps.toFixed(1)} FPS`;
  return `${(1 / fps).toFixed(1)} s/frame`;
}

export const ExecutionPage: React.FC = () => {
  const { data: gamesData, error: gamesError } = useGames();
  const { devices, loading: loadingDevices, error: devicesError } = useAdbDevices(true);
  const [commands, setCommands] = useState<CommandDto[]>([]);
  const [loadingCommands, setLoadingCommands] = useState(true);
  const [selectedGameId, setSelectedGameId] = useState<string>('');
  const [selectedAdbSerial, setSelectedAdbSerial] = useState<string>('');
  const [selectedCommandId, setSelectedCommandId] = useState<string | undefined>(undefined);
  const [running, setRunning] = useState(false);
  const [message, setMessage] = useState<string | undefined>(undefined);
  const [error, setError] = useState<string | undefined>(undefined);
  const [runningSessions, setRunningSessions] = useState<RunningSessionDto[]>([]);
  const [runningSessionsLoading, setRunningSessionsLoading] = useState(true);
  const [commandsError, setCommandsError] = useState<string | undefined>(undefined);
  const [commandMessage, setCommandMessage] = useState<string | undefined>(undefined);
  const [commandError, setCommandError] = useState<string | undefined>(undefined);
  const [executing, setExecuting] = useState(false);
  const [sequences, setSequences] = useState<SequenceDto[]>([]);
  const [loadingSequences, setLoadingSequences] = useState(true);
  const [selectedSequenceId, setSelectedSequenceId] = useState<string | undefined>(undefined);
  const [sequenceMessage, setSequenceMessage] = useState<string | undefined>(undefined);
  const [sequenceError, setSequenceError] = useState<string | undefined>(undefined);
  /** Ad-hoc parameter values, keyed by sequence id so switching selection keeps each one's entries. */
  const [sequenceParameterValues, setSequenceParameterValues] =
    useState<Record<string, ParameterBinding[]>>({});
  const [executingSequence, setExecutingSequence] = useState(false);

  const gameLookup = useMemo(() => {
    const map = new Map<string, string>();
    (gamesData ?? []).forEach((g) => map.set(g.id, g.name));
    return map;
  }, [gamesData]);

  const refreshRunningSessions = useCallback(async () => {
    setRunningSessionsLoading(true);
    try {
      const data = await getRunningSessions();
      if (Array.isArray(data)) {
        setRunningSessions(data);
      } else {
        setRunningSessions([]);
        setError('Unexpected response while loading running sessions');
      }
    } catch (err: any) {
      setRunningSessions([]);
      setError(err?.message ?? 'Failed to load running sessions');
    } finally {
      setRunningSessionsLoading(false);
    }
  }, []);

  useEffect(() => {
    const load = async () => {
      setLoadingCommands(true);
      setCommandsError(undefined);
      try {
        const data = await listCommands();
        if (Array.isArray(data)) {
          setCommands(data);
        } else {
          setCommands([]);
          setCommandsError('Unexpected response while loading commands');
        }
      } catch (err: any) {
        setCommands([]);
        setCommandsError(err?.message ?? 'Failed to load commands');
      } finally {
        setLoadingCommands(false);
      }
    };
    void load();
  }, []);

  useEffect(() => {
    void refreshRunningSessions();
  }, [refreshRunningSessions]);

  useEffect(() => {
    const load = async () => {
      setLoadingSequences(true);
      try {
        const data = await listSequences();
        if (Array.isArray(data)) {
          setSequences(data);
        } else {
          setSequences([]);
        }
      } catch (err: any) {
        setSequences([]);
      } finally {
        setLoadingSequences(false);
      }
    };
    void load();
  }, []);

  useEffect(() => {
    if (!selectedGameId && (gamesData?.length ?? 0) > 0) {
      setSelectedGameId(gamesData![0].id);
    }
  }, [gamesData, selectedGameId]);

  useEffect(() => {
    if (!selectedAdbSerial && devices.length > 0) {
      setSelectedAdbSerial(devices[0].serial);
    }
  }, [devices, selectedAdbSerial]);

  useEffect(() => {
    if (!selectedCommandId && commands.length > 0) {
      setSelectedCommandId(commands[0].id);
    }
  }, [commands, selectedCommandId]);

  // Derive the effective selection so the dropdown's value and the execute handler never
  // diverge: a controlled <select> would otherwise default its DOM value to the first option
  // while state lags behind a separate auto-select effect, leaving the handler reading undefined.
  const effectiveSequenceId = selectedSequenceId ?? sequences[0]?.id;

  // Feature 078: the selected sequence's declarations, and the values supplied for this ad-hoc run.
  const selectedSequence = sequences.find((s) => s.id === effectiveSequenceId);
  const sequenceParameters = useMemo(() => selectedSequence?.parameters ?? [], [selectedSequence]);
  const suppliedParameters = sequenceParameterValues[effectiveSequenceId ?? ''] ?? [];
  const missingRequiredParameters = sequenceParameters
    .filter((p) => p.required && (p.default ?? null) === null)
    .filter((p) => {
      const bound = suppliedParameters.find((b) => b.name === p.name);
      return bound?.value === null || bound?.value === undefined;
    })
    .map((p) => p.name);

  const selectedRunningSession = useMemo(() => {
    if (!selectedGameId || !selectedAdbSerial) return undefined;
    return runningSessions.find((s) => s.gameId === selectedGameId && s.emulatorId === selectedAdbSerial);
  }, [selectedGameId, selectedAdbSerial, runningSessions]);

  const cachedSession = selectedRunningSession ?? runningSessions[0];

  const primaryRunDetails = selectedRunningSession ?? runningSessions[0];

  const handleRun = async () => {
    const adbSerial = selectedAdbSerial;
    const gameId = selectedGameId;
    if (!gameId || !adbSerial) {
      setError('Select both game and adb serial before starting a session.');
      return;
    }

    setRunning(true);
    setMessage(undefined);
    setError(undefined);

    try {
      const response = await startSession({ gameId, adbSerial });
      const runningList = Array.isArray(response.runningSessions) ? response.runningSessions : [];
      if (!Array.isArray(response.runningSessions)) {
        setError('Unexpected response while starting session');
      }
      setRunningSessions(runningList);
      setMessage(`Session ready: ${response.sessionId ?? ''}`.trim());
    } catch (err: any) {
      if (err instanceof ApiError) {
        setError(err.message);
      } else {
        setError(err?.message ?? 'Failed to start session');
      }
    } finally {
      setRunning(false);
      void refreshRunningSessions();
    }
  };

  const handleExecuteCommand = async () => {
    if (!selectedCommandId) {
      setCommandError('Select a command to execute.');
      return;
    }

    setExecuting(true);
    setCommandMessage(undefined);
    setCommandError(undefined);

    if (!cachedSession) {
      setExecuting(false);
      setCommandError('No running session available. Start a session first.');
      return;
    }
    const resolvedSessionId = cachedSession.sessionId;

    try {
      const result = await forceExecuteCommand(selectedCommandId, resolvedSessionId);
      const accepted = typeof result?.accepted === 'number' ? result.accepted : undefined;
      const stepOutcomes = Array.isArray(result?.stepOutcomes) ? result.stepOutcomes : [];
      const executedSteps = stepOutcomes.filter((o) => `${o.status ?? ''}`.toLowerCase() === 'executed').length;

      if ((accepted ?? 0) <= 0 && stepOutcomes.length > 0 && executedSteps === 0) {
        const firstOutcome = stepOutcomes.find((o) => o.reason || o.status);
        const firstReason = firstOutcome?.reason ?? firstOutcome?.status;
        const normalizedReason = firstReason ? firstReason.replace(/_/g, ' ') : undefined;
        const isEnsureGameRunning = stepOutcomes.some((o) => o.stepType === 'ensure-game-running');
        setCommandMessage(undefined);
        if (isEnsureGameRunning) {
          setCommandError(normalizedReason ?? 'Game was not running (launch attempted).');
        } else {
          setCommandError(normalizedReason
            ? `Command did not execute any tap: ${normalizedReason}`
            : 'Command did not execute any tap.');
        }
        return;
      }

      setCommandMessage(accepted !== undefined ? `Command accepted: ${accepted}` : 'Command submitted');
    } catch (err: any) {
      if (err instanceof ApiError) {
        setCommandError(err.message);
        if (err.status === 404 || err.status === 409) {
          void refreshRunningSessions();
        }
      } else {
        setCommandError(err?.message ?? 'Failed to execute command');
      }
    } finally {
      setExecuting(false);
    }
  };

  const handleExecuteSequence = async () => {
    if (!effectiveSequenceId) {
      setSequenceError('Select a sequence to execute.');
      return;
    }

    // Feature 078 (FR-031): an ad-hoc run has no queue, so nothing supplies the built-ins. Refuse
    // locally when a required parameter has neither a value nor a default, matching the backend's
    // 409 — better to say so before the run than to fail a step mid-way.
    if (missingRequiredParameters.length > 0) {
      setSequenceError(
        `Supply a value for ${missingRequiredParameters.join(', ')} before running this sequence.`,
      );
      return;
    }

    setExecutingSequence(true);
    setSequenceMessage(undefined);
    setSequenceError(undefined);

    try {
      // Omit the argument entirely when nothing is supplied, so an unparametrized run makes exactly
      // the call it always did — passing an explicit `undefined` would still change the arity.
      if (suppliedParameters.length > 0) {
        await executeSequence(effectiveSequenceId, cachedSession?.sessionId, suppliedParameters);
      } else {
        await executeSequence(effectiveSequenceId, cachedSession?.sessionId);
      }
      setSequenceMessage('Sequence executed successfully.');
    } catch (err: any) {
      if (err instanceof ApiError) {
        setSequenceError(err.message);
      } else {
        setSequenceError(err?.message ?? 'Failed to execute sequence');
      }
    } finally {
      setExecutingSequence(false);
    }
  };

  const handleStopSession = async (sessionId: string) => {
    if (!sessionId) return;
    setError(undefined);
    try {
      await stopSession(sessionId);
      setMessage('Session stopped.');
    } catch (err: any) {
      if (err instanceof ApiError) setError(err.message);
      else setError(err?.message ?? 'Failed to stop session');
    } finally {
      void refreshRunningSessions();
    }
  };

  const selectSession = (session: RunningSessionDto) => {
    setSelectedGameId(session.gameId);
    setSelectedAdbSerial(session.emulatorId);
  };

  const chipOf = (status: string): { state: ChipState; text: string } => {
    const normalized = `${status ?? ''}`.toLowerCase();
    if (normalized === 'running') return { state: 'running', text: 'Running' };
    if (normalized === 'stopping') return { state: 'paused', text: 'Stopping' };
    return { state: 'unknown', text: 'Unknown' };
  };

  const sessionHelp = cachedSession
    ? 'The command runs in the selected session.'
    : 'No session is running. Start a session first.';

  return (
    <div className="execution-view">
      <PageHeader title="Execution" />
      <div className="execution-grid">
        <section className="ui-card-block execution-card" aria-label="Session">
          <h3>Session</h3>
          <div className="ui-message-area">
            {gamesError && <div className="form-error" role="alert">{gamesError}</div>}
            {devicesError && <div className="form-error" role="alert">{devicesError}</div>}
            {error && <div className="form-error" role="alert">{error}</div>}
            {message && <div className="form-hint" role="status">{message}</div>}
          </div>

          <div className="execution-fields">
            <div className="ui-field">
              <label className="ui-field__label" htmlFor="connect-game-select">Game</label>
              <select
                id="connect-game-select"
                className="ui-field__input"
                value={selectedGameId}
                onChange={(e) => setSelectedGameId(e.target.value)}
                disabled={running || (gamesData?.length ?? 0) === 0}
              >
                {(gamesData ?? []).map((g) => (
                  <option key={g.id} value={g.id}>{g.name}</option>
                ))}
              </select>
              {(gamesData?.length ?? 0) === 0 && <div className="ui-field__help">No games available.</div>}
            </div>

            <div className="ui-field">
              <label className="ui-field__label" htmlFor="connect-adb-select">Device</label>
              <select
                id="connect-adb-select"
                className="ui-field__input"
                value={selectedAdbSerial}
                onChange={(e) => setSelectedAdbSerial(e.target.value)}
                disabled={running || loadingDevices || devices.length === 0}
              >
                {devices.map((d) => (
                  <option key={d.serial} value={d.serial}>{d.serial}{d.state ? ` (${d.state})` : ''}</option>
                ))}
              </select>
              {loadingDevices && <div className="ui-field__help">Loading adb devices...</div>}
              {!loadingDevices && devices.length === 0 && <div className="ui-field__help">No adb devices detected.</div>}
            </div>
          </div>

          <div className="execution-card__actions">
            <Button variant="primary" onClick={handleRun} disabled={running || !selectedGameId || !selectedAdbSerial}>Start session</Button>
          </div>

          <h4 className="execution-card__subtitle">Running sessions</h4>
          {runningSessionsLoading && <div className="form-hint">Loading running sessions...</div>}
          {!runningSessionsLoading && runningSessions.length === 0 && <div className="form-hint">No running sessions.</div>}
          {!runningSessionsLoading && runningSessions.length > 0 && (
            <ul className="running-sessions-list execution-session-list" aria-label="Running sessions">
              {runningSessions.map((s) => {
                const chip = chipOf(s.status);
                const selected = selectedRunningSession?.sessionId === s.sessionId;
                const gameName = gameLookup.get(s.gameId) ?? s.gameId;
                return (
                  <li key={s.sessionId} className={`running-session-row${selected ? ' running-session-row--selected' : ''}`}>
                    <button
                      type="button"
                      className="execution-session-row__main"
                      aria-pressed={selected}
                      aria-label={`Select session of ${gameName} on ${s.emulatorId || 'no device'}`}
                      onClick={() => selectSession(s)}
                    >
                      <span className="execution-session-row__name">{gameName}</span>
                      <span className="ui-muted execution-session-row__device">{s.emulatorId || '—'}</span>
                      <StatusChip state={chip.state} text={chip.text} />
                      {s.captureRateFps != null && s.captureRateFps > 0 && (
                        <span className="ui-muted running-session-capture-rate">{formatCaptureRate(s.captureRateFps)}</span>
                      )}
                    </button>
                    <IconButton
                      icon="stop"
                      label={`Stop session of ${gameName}`}
                      title="Stop"
                      tone="danger"
                      disabled={running || executing}
                      onClick={() => handleStopSession(s.sessionId)}
                    />
                  </li>
                );
              })}
            </ul>
          )}

          <RunDetails
            loading={runningSessionsLoading}
            session={primaryRunDetails}
            gameName={primaryRunDetails ? gameLookup.get(primaryRunDetails.gameId) : undefined}
          />
        </section>

        <div className="execution-column">
          <section className="ui-card-block execution-card" aria-label="Run a command">
            <h3>Run a command</h3>
            <div className="ui-message-area">
              {commandsError && <div className="form-error" role="alert">{commandsError}</div>}
              {commandError && <div className="form-error" role="alert">{commandError}</div>}
              {commandMessage && <div className="form-hint" role="status">{commandMessage}</div>}
            </div>
            <div className="ui-field">
              <label className="ui-field__label" htmlFor="command-select">Command</label>
              <select
                id="command-select"
                className="ui-field__input"
                value={selectedCommandId ?? ''}
                onChange={(e) => { setSelectedCommandId(e.target.value); setCommandMessage(undefined); setCommandError(undefined); }}
                disabled={loadingCommands || executing || commands.length === 0}
              >
                {commands.map((c) => (
                  <option key={c.id} value={c.id}>{c.name}</option>
                ))}
              </select>
              {loadingCommands && <div className="ui-field__help">Loading commands...</div>}
              {!loadingCommands && commands.length === 0 && <div className="ui-field__help">No commands available.</div>}
              <div className="ui-field__help">{sessionHelp}</div>
            </div>
            <div className="execution-card__actions">
              <Button variant="secondary" onClick={handleExecuteCommand} disabled={executing || loadingCommands || commands.length === 0}>Run command</Button>
            </div>
          </section>

          <section className="ui-card-block execution-card" aria-label="Run a sequence">
            <h3>Run a sequence</h3>
            <div className="ui-message-area">
              {sequenceError && <div className="form-error" role="alert">{sequenceError}</div>}
              {sequenceMessage && <div className="form-hint" role="status">{sequenceMessage}</div>}
            </div>
            <div className="ui-field">
              <label className="ui-field__label" htmlFor="sequence-select">Sequence</label>
              <select
                id="sequence-select"
                className="ui-field__input"
                value={effectiveSequenceId ?? ''}
                onChange={(e) => { setSelectedSequenceId(e.target.value); setSequenceMessage(undefined); setSequenceError(undefined); }}
                disabled={loadingSequences || executingSequence || sequences.length === 0}
              >
                {sequences.map((s) => (
                  <option key={s.id} value={s.id}>{s.name}</option>
                ))}
              </select>
              {loadingSequences && <div className="ui-field__help">Loading sequences...</div>}
              {!loadingSequences && sequences.length === 0 && <div className="ui-field__help">No sequences available.</div>}
              <div className="ui-field__help">The sequence runs all its steps in order.</div>
            </div>

            {/*
              Feature 078 (FR-031): a run started here has no queue behind it, so the queue built-ins are
              not in scope. Anything the sequence declares must be supplied (or defaulted) up front.
            */}
            {sequenceParameters.length > 0 && (
              <div className="ui-field">
                <ParameterBindingForm
                  declarations={sequenceParameters}
                  bindings={suppliedParameters}
                  disabled={executingSequence || loadingSequences}
                  onChange={(bindings) => {
                    setSequenceParameterValues((prev) => ({ ...prev, [effectiveSequenceId ?? '']: bindings }));
                    setSequenceError(undefined);
                  }}
                />
                <div className="ui-field__help">
                  This run is not attached to a queue, so <code>queue.…</code> values are unavailable here.
                </div>
              </div>
            )}

            <div className="execution-card__actions">
              <Button
                variant="secondary"
                onClick={handleExecuteSequence}
                disabled={executingSequence || loadingSequences || sequences.length === 0 || missingRequiredParameters.length > 0}
              >
                Run sequence
              </Button>
              {missingRequiredParameters.length > 0 && (
                <span className="ui-field__help">Supply a value for {missingRequiredParameters.join(', ')} first</span>
              )}
            </div>
          </section>
        </div>
      </div>
    </div>
  );
};
