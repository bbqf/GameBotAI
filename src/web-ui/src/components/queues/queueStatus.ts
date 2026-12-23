import type { QueueDetailDto, QueueDto, QueueHealthDto, QueueMonitorDto } from '../../services/queues';
import type { ChipState } from '../ui/StatusChip';

/** The data of a queue that the status of the UI reads (feature 239). */
export type QueueStatusInput = Pick<QueueDto, 'status' | 'operatorPause' | 'failurePolicyPaused' | 'deviceLiveness'>;

/** Gives the status input of a detail page. The health block is newer than the queue, so it wins. */
export const queueStatusInput = (
  detail: QueueStatusInput & Pick<QueueDetailDto, 'health'>,
  health?: QueueHealthDto | null
): QueueStatusInput => {
  const current = health ?? detail.health;
  return {
    status: detail.status,
    operatorPause: current?.operatorPause ?? detail.operatorPause,
    failurePolicyPaused: current ? current.pauseKind === 'failurePolicy' : detail.failurePolicyPaused,
    deviceLiveness: current?.deviceLiveness?.state ?? detail.deviceLiveness,
  };
};

/** True when the monitor shows a sequence that runs now. An idle pause is not a sequence. */
export const hasRunningSequence = (monitor: QueueMonitorDto | null | undefined): boolean =>
  Boolean(monitor?.current && monitor.current.scheduleKind !== 'IdlePause');

/** True when the queue runs but only waits for a later time. No data means "not idle". */
export const isQueueIdle = (monitor: QueueMonitorDto | null | undefined): boolean =>
  Boolean(monitor) && !hasRunningSequence(monitor) && monitor?.hasDueWork === false;

/**
 * The chip state and text of a queue. The first rule that agrees wins: not started, failure-policy pause, operator
 * pause, pausing, idle, running.
 */
export const queueChipState = (
  queue: QueueStatusInput,
  monitor?: QueueMonitorDto | null
): { state: ChipState; text: string } => {
  if (queue.status !== 'Running') {
    return queue.status === 'Stopped' ? { state: 'stopped', text: 'Stopped' } : { state: 'unknown', text: 'Unknown' };
  }
  if (queue.failurePolicyPaused || queue.operatorPause === 'paused') return { state: 'paused', text: 'Paused' };
  if (queue.operatorPause === 'pausing') return { state: 'paused', text: 'Pausing' };
  return isQueueIdle(monitor) ? { state: 'idle', text: 'Idle' } : { state: 'running', text: 'Running' };
};
