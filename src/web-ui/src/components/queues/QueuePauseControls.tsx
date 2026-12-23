import React, { useCallback, useEffect, useRef, useState } from 'react';
import { usePolling } from '../../hooks/usePolling';
import { getQueueHealth, pauseQueue, resumeQueue, QueueHealthDto, OperatorPauseState } from '../../services/queues';
import { Button } from '../ui';
import './QueuePauseControls.css';

/** How often the state of the pause is read while the queue runs. */
const POLL_INTERVAL_MS = 2500;

export type QueuePauseControlsProps = {
  queueId: string;
  /**
   * The health block of the queue, when the parent already reads it (the phone view does). The component then reads
   * nothing itself. Leave it out, and the component reads the health about every 2.5 s.
   */
  health?: QueueHealthDto | null;
  /** False stops the reads, for example while the connection is lost. Default true. */
  enabled?: boolean;
  /** Called after a pause, a resume, or a cancel, so that the parent can read its own data again. */
  onChanged?: () => void;
  /** Extra controls that belong beside the pause buttons. */
  children?: React.ReactNode;
  /**
   * 'panel' shows the state text and the buttons (the default). 'button' shows one shared button with the current text
   * and call, for the header of the detail page and the footer of the phone (feature 210).
   */
  variant?: 'panel' | 'button';
  /** For the 'button' variant: the button fills the width of its bar. */
  block?: boolean;
};

const errorText = (err: unknown): string => (err instanceof Error && err.message ? err.message : 'The request failed.');

const formatSince = (iso: string | null | undefined): string => {
  if (!iso) return '';
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '';
  return d.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
};

/**
 * Pause and resume of a running queue (feature 171). "Pause" lets the running sequence finish. Then the queue waits
 * between sequences and starts no new one until "Resume". A pause that waits for the running sequence shows
 * "Pausing", and the operator can cancel it. The component shows nothing when the queue does not run. It is not
 * the "Pause when idle" setting of the queue.
 */
export const QueuePauseControls: React.FC<QueuePauseControlsProps> = ({ queueId, health: healthProp, enabled = true, onChanged, children, variant = 'panel', block }) => {
  const controlled = healthProp !== undefined;
  const [health, setHealth] = useState<QueueHealthDto | null>(controlled ? healthProp : null);
  const [state, setState] = useState<OperatorPauseState | null>(controlled && healthProp ? healthProp.operatorPause ?? 'none' : null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | undefined>(undefined);
  const busyRef = useRef(false);

  const apply = useCallback((next: QueueHealthDto | null) => {
    setHealth(next);
    setState(next ? next.operatorPause ?? 'none' : null);
  }, []);

  // A parent that reads the health itself gives the newest value here.
  useEffect(() => {
    if (healthProp !== undefined && !busyRef.current) apply(healthProp);
  }, [healthProp, apply]);

  const read = useCallback(() => {
    if (busyRef.current) return;
    Promise.resolve()
      .then(() => getQueueHealth(queueId))
      .then((next) => {
        if (busyRef.current) return;
        apply(next ?? null);
      })
      .catch(() => {
        // A failed read keeps the last state. The next read tries again.
      });
  }, [queueId, apply]);

  usePolling(read, { intervalMs: POLL_INTERVAL_MS, enabled: enabled && !controlled });

  const run = async (call: () => Promise<void>) => {
    busyRef.current = true;
    setBusy(true);
    setError(undefined);
    try {
      await call();
      onChanged?.();
    } catch (err) {
      setError(errorText(err));
    } finally {
      busyRef.current = false;
      setBusy(false);
    }
  };

  const onPause = () => run(async () => {
    const result = await pauseQueue(queueId);
    setState(result.operatorPause);
  });

  // Feature 239: the failure policy holds the queue. Only "Resume" releases it, so it comes before each other state.
  const failed = health?.pauseKind === 'failurePolicy';

  const onResume = () => run(async () => {
    await resumeQueue(queueId);
    if (!failed) {
      setState('none');
      return;
    }
    // A second pause can still be in force, so the state comes from a new read.
    apply((await getQueueHealth(queueId)) ?? null);
  });

  if (!health) return null;

  const current: OperatorPauseState = state ?? 'none';
  if (variant === 'button') {
    const text = failed ? 'Resume' : current === 'none' ? 'Pause' : current === 'pausing' ? 'Cancel pause' : 'Resume';
    return (
      <span className="queue-pause-controls queue-pause-controls--button" data-testid="queue-pause-controls">
        <Button
          icon={failed || current === 'paused' ? 'play' : 'pause'}
          className={block ? 'ui-button--block' : undefined}
          disabled={busy}
          testId="queue-pause-button"
          onClick={() => void (!failed && current === 'none' ? onPause() : onResume())}
        >
          {text}
        </Button>
        {error && <p className="form-error queue-pause-controls__error" role="alert">{error}</p>}
      </span>
    );
  }
  if (failed) {
    return (
      <div className="queue-pause-controls" data-testid="queue-pause-controls">
        <p className="queue-pause-controls__state queue-pause-controls__state--paused" role="status" data-testid="queue-pause-state">
          Paused after failures
          {health.pausedAt ? ` — since ${formatSince(health.pausedAt)}` : ''}
        </p>
        <button type="button" disabled={busy} onClick={() => void onResume()}>Resume</button>
        {children}
        {error && <p className="form-error queue-pause-controls__error" role="alert">{error}</p>}
      </div>
    );
  }
  return (
    <div className="queue-pause-controls" data-testid="queue-pause-controls">
      {current === 'pausing' && (
        <p className="queue-pause-controls__state" role="status" data-testid="queue-pause-state">
          Pausing (waiting for the running sequence)
        </p>
      )}
      {current === 'paused' && (
        <p className="queue-pause-controls__state queue-pause-controls__state--paused" role="status" data-testid="queue-pause-state">
          Paused (between sequences)
          {health.pausedAt ? ` — since ${formatSince(health.pausedAt)}` : ''}
        </p>
      )}
      {current === 'none' && (
        <button type="button" disabled={busy} onClick={() => void onPause()}>Pause</button>
      )}
      {current === 'pausing' && (
        <button type="button" disabled={busy} onClick={() => void onResume()}>Cancel pause</button>
      )}
      {current === 'paused' && (
        <button type="button" disabled={busy} onClick={() => void onResume()}>Resume</button>
      )}
      {children}
      {error && <p className="form-error queue-pause-controls__error" role="alert">{error}</p>}
    </div>
  );
};
