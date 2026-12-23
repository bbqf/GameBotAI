import { getQueueMonitor, listQueues, type QueueDto, type QueueMonitorDto } from './queues';

/** The queues and the monitor of each started queue (feature 239). */
export type QueueOverview = {
  queues: QueueDto[];
  /** Keyed by queue ID. A queue with no entry has no data (not started, or the read failed). */
  monitors: Record<string, QueueMonitorDto>;
};

/** Read the queues, then the monitor of each started queue. A failed monitor read gives no entry. */
export const loadQueueOverview = async (): Promise<QueueOverview> => {
  const queues = await listQueues();
  if (!Array.isArray(queues)) throw new Error('The list of queues did not load.');
  const results = await Promise.all(
    queues
      .filter((q) => q.status === 'Running')
      .map(async (q) => {
        try {
          return [q.id, await getQueueMonitor(q.id)] as const;
        } catch {
          return [q.id, null] as const;
        }
      })
  );
  const monitors: Record<string, QueueMonitorDto> = {};
  for (const [id, monitor] of results) if (monitor) monitors[id] = monitor;
  return { queues, monitors };
};
