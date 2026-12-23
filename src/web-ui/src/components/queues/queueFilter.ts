import type { QueueDto, QueueMonitorDto } from '../../services/queues';
import { queueChipState } from './queueStatus';

/** The values of the Status filter of the Queues list. An empty value shows all queues. */
export type QueueStatusFilter = '' | 'running' | 'idle' | 'paused' | 'stopped';

export const QUEUE_STATUS_FILTER_OPTIONS: { value: QueueStatusFilter; label: string }[] = [
  { value: '', label: 'All statuses' },
  { value: 'running', label: 'Running' },
  { value: 'idle', label: 'Idle' },
  { value: 'paused', label: 'Paused' },
  { value: 'stopped', label: 'Stopped' },
];

/**
 * The queues that agree with the filter bar. The name filter finds the text in the name and ignores the case. The status
 * filter uses the state of the status chip, so "Paused" also finds a queue that is pausing.
 */
export const filterQueues = (
  queues: QueueDto[],
  name: string,
  status: QueueStatusFilter = '',
  monitors: Record<string, QueueMonitorDto> = {}
): QueueDto[] => {
  const needle = name.trim().toLowerCase();
  return queues.filter((q) => {
    if (needle && !q.name.toLowerCase().includes(needle)) return false;
    if (status && queueChipState(q, monitors[q.id]).state !== status) return false;
    return true;
  });
};
