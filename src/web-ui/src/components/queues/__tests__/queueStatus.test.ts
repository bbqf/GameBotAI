import { isQueueIdle, queueChipState, queueStatusInput, type QueueStatusInput } from '../queueStatus';
import type { QueueMonitorDto } from '../../../services/queues';

describe('queueChipState', () => {
  it.each([
    [{ status: 'Running', operatorPause: 'paused' }, { state: 'paused', text: 'Paused' }],
    [{ status: 'Running', operatorPause: 'none' }, { state: 'running', text: 'Running' }],
    [{ status: 'Running', operatorPause: 'pausing' }, { state: 'paused', text: 'Pausing' }],
    [{ status: 'Running' }, { state: 'running', text: 'Running' }],
    [{ status: 'Stopped' }, { state: 'stopped', text: 'Stopped' }],
    [{ status: 'Other' }, { state: 'unknown', text: 'Unknown' }],
  ])('maps %j', (queue, expected) => {
    expect(queueChipState(queue as any)).toEqual(expected);
  });
});

describe('queueChipState with the monitor (feature 239)', () => {
  const running = { status: 'Running' } as QueueStatusInput;
  const idle = { current: null, hasDueWork: false } as unknown as QueueMonitorDto;
  const pausing = { ...idle, current: { scheduleKind: 'IdlePause' } } as unknown as QueueMonitorDto;
  const busy = { ...idle, current: { scheduleKind: 'OncePerRun' } } as unknown as QueueMonitorDto;

  it('shows Idle only when nothing runs and no work is due', () => {
    expect(queueChipState(running, idle)).toEqual({ state: 'idle', text: 'Idle' });
    expect(queueChipState(running, pausing)).toEqual({ state: 'idle', text: 'Idle' });
    expect(queueChipState(running, busy)).toEqual({ state: 'running', text: 'Running' });
    expect(queueChipState(running, { current: null } as unknown as QueueMonitorDto)).toEqual({ state: 'running', text: 'Running' });
    expect(queueChipState(running, undefined)).toEqual({ state: 'running', text: 'Running' });
    expect(isQueueIdle(null)).toBe(false);
  });

  it('lets a pause win over Idle', () => {
    expect(queueChipState({ ...running, failurePolicyPaused: true }, idle)).toEqual({ state: 'paused', text: 'Paused' });
    expect(queueChipState({ ...running, operatorPause: 'paused' }, idle)).toEqual({ state: 'paused', text: 'Paused' });
    expect(queueChipState({ ...running, operatorPause: 'pausing' }, idle)).toEqual({ state: 'paused', text: 'Pausing' });
  });

  it('takes the newer values from the health block', () => {
    const detail = { status: 'Running', operatorPause: 'none', deviceLiveness: 'live', failurePolicyPaused: false } as const;

    expect(queueStatusInput(detail, { paused: true, pauseKind: 'failurePolicy', operatorPause: 'paused', deviceLiveness: { state: 'not_live' } }))
      .toEqual({ status: 'Running', operatorPause: 'paused', failurePolicyPaused: true, deviceLiveness: 'not_live' });
    expect(queueStatusInput(detail, null))
      .toEqual({ status: 'Running', operatorPause: 'none', failurePolicyPaused: false, deviceLiveness: 'live' });
  });
});
