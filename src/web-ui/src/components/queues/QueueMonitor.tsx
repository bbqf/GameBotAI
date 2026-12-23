import React, { useCallback, useEffect, useRef, useState } from 'react';
import { getQueueMonitor, QueueMonitorDto } from '../../services/queues';
import { NowRunningCard } from './NowRunningCard';

// Poll interval for the live monitor. Kept within the spec's 2–3s auto-refresh target (FR-007).
const POLL_INTERVAL_MS = 2500;

export type QueueMonitorProps = {
  queueId: string;
  /** Invoked when the operator returns to the editor from the ended state. */
  onReturnToEditor?: () => void;
  /** Called with each snapshot that the poll reads. The detail page uses the run start time. */
  onSnapshot?: (snapshot: QueueMonitorDto) => void;
  /** The activity text of the queue, for the "Now" row of the card (feature 239). */
  activity?: string;
  /** Opens the monitor of the emulator of the run (feature 239). */
  onOpenMonitor?: (sessionId: string) => void;
};

/**
 * Read-only live "playlist" for a running queue (feature 072): the sequence running now and the
 * ordered up-next list, each with its schedule reason and expected time. Polls
 * <c>GET /api/queues/{id}/monitor</c> every ~2.5s while mounted; a poll returning <c>running:false</c>
 * switches to an "ended" state and stops polling. No run controls — start/stop/schedule stay in the
 * queues overview.
 */
export const QueueMonitor: React.FC<QueueMonitorProps> = ({ queueId, onReturnToEditor, onSnapshot, activity, onOpenMonitor }) => {
  const [snapshot, setSnapshot] = useState<QueueMonitorDto | undefined>(undefined);
  const [error, setError] = useState<string | undefined>(undefined);
  const stoppedRef = useRef(false);
  const onSnapshotRef = useRef(onSnapshot);
  onSnapshotRef.current = onSnapshot;

  const poll = useCallback(async () => {
    try {
      const data = await getQueueMonitor(queueId);
      setSnapshot(data);
      onSnapshotRef.current?.(data);
      setError(undefined);
      if (!data.running) stoppedRef.current = true;
    } catch (err: any) {
      setError(err?.message ?? 'Failed to load monitor');
    }
  }, [queueId]);

  useEffect(() => {
    stoppedRef.current = false;
    void poll();
    const timer = setInterval(() => {
      if (stoppedRef.current) return; // run ended → stop refreshing (interval cleared on unmount)
      void poll();
    }, POLL_INTERVAL_MS);
    return () => clearInterval(timer);
  }, [poll]);

  return <NowRunningCard snapshot={snapshot} error={error} onReturnToEditor={onReturnToEditor} activity={activity} onOpenMonitor={onOpenMonitor} />;
};
