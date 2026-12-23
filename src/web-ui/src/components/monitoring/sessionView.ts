import type { ChipState } from '../ui/StatusChip';
import type { MonitoredSessionDto, MonitoredSessionState } from '../../services/monitoringApi';
import type { QueueDto, QueueMonitorDto } from '../../services/queues';
import { buildQueueActivity } from '../queues/queueActivity';
import { hasRunningSequence } from '../queues/queueStatus';

const chipTable: Record<MonitoredSessionState, { state: ChipState; text: string }> = {
  live: { state: 'done', text: 'Live' },
  no_answer: { state: 'failed', text: 'No answer' },
  restarting: { state: 'paused', text: 'Restarting' },
  stopping: { state: 'stopped', text: 'Stopping' }
};

/** The chip state and text for a session state. An unknown state shows its own value. */
export const sessionChip = (state: string): { state: ChipState; text: string } =>
  chipTable[state as MonitoredSessionState] ?? { state: 'unknown', text: state };

/**
 * The text of the current work of an emulator (feature 239). The first rule that agrees wins: the sequence of the
 * session, no queue, no queue data, the sequence of the monitor, the activity of the owner queue.
 */
export const sessionActivity = (
  session: Pick<MonitoredSessionDto, 'currentSequenceName' | 'ownerQueueId'>,
  queue: QueueDto | undefined,
  monitor: QueueMonitorDto | undefined
): string => {
  if (session.currentSequenceName) return session.currentSequenceName;
  if (!session.ownerQueueId) return 'No queue';
  if (!queue) return '—';
  const current = monitor?.current;
  if (current && hasRunningSequence(monitor)) return current.sequenceName ?? current.sequenceId;
  return buildQueueActivity(queue, monitor);
};

/** The queue name for a second line: null when there is no name, or when the title already contains it. */
export const queueNameLine = (session: Pick<MonitoredSessionDto, 'name' | 'ownerQueueName'>): string | null => {
  const queue = session.ownerQueueName;
  return queue && !session.name.includes(queue) ? queue : null;
};

/** The start time as a short local date and time. A value that is not a date gives "—". */
export const startedText = (iso: string | null | undefined, locale?: string): string => {
  const date = new Date(iso ?? '');
  if (Number.isNaN(date.getTime())) return '—';
  return new Intl.DateTimeFormat(locale, { dateStyle: 'short', timeStyle: 'short' }).format(date);
};
