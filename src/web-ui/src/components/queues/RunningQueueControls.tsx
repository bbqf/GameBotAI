import React, { useCallback, useState } from 'react';
import { usePolling } from '../../hooks/usePolling';
import { getQueueHealth, QueueHealthDto } from '../../services/queues';
import { QueueDeviceState } from './QueueDeviceState';
import { TemplateChangesNotice } from './TemplateChangesNotice';

/** How often the pause state is read while the detail page of a running queue is open. */
const HEALTH_POLL_INTERVAL_MS = 2500;

/** Reads the health block of a running queue about every 2.5 s (feature 171). A failed read keeps the last value. */
export const useQueueHealth = (queueId: string, enabled = true) => {
  const [health, setHealth] = useState<QueueHealthDto | null>(null);

  const read = useCallback(() => {
    Promise.resolve()
      .then(() => getQueueHealth(queueId))
      .then((next) => setHealth(next ?? null))
      .catch(() => {
        // A failed read keeps the last state. The next read tries again.
      });
  }, [queueId]);

  usePolling(read, { intervalMs: HEALTH_POLL_INTERVAL_MS, enabled });
  return { health, read };
};

export type RunningQueueControlsProps = {
  queueId: string;
  /** The health block that the page reads with `useQueueHealth`. */
  health: QueueHealthDto | null;
  /** False when the queue has no linked template. The notice then shows nothing. */
  hasTemplate: boolean;
  /** Change this value to read the waiting changes again, for example after a template save. */
  refreshKey?: number;
  /** True when the queue has device recovery with the action reboot-instance (feature 199). */
  recoveryOn?: boolean;
  /** Called after changes are applied. */
  onChanged?: () => void;
};

/**
 * The device state and the notice of waiting template changes, for the detail page of a running queue (feature 173).
 * The pause button sits in the page header (feature 210), and it uses the same health block.
 */
export const RunningQueueControls: React.FC<RunningQueueControlsProps> = ({ queueId, health, hasTemplate, refreshKey, recoveryOn = false, onChanged }) => (
  <div className="running-queue-controls">
    <QueueDeviceState liveness={health?.deviceLiveness} recoveryOn={recoveryOn} />
    <TemplateChangesNotice
      queueId={queueId}
      hasTemplate={hasTemplate}
      paused={health?.operatorPause === 'paused'}
      refreshKey={refreshKey}
      onChanged={onChanged}
    />
  </div>
);
