import { queueNameLine, sessionActivity, sessionChip, startedText } from '../sessionView';
import type { QueueDto, QueueMonitorDto } from '../../../services/queues';

describe('sessionView', () => {
  it.each([
    ['live', 'done', 'Live'],
    ['no_answer', 'failed', 'No answer'],
    ['restarting', 'paused', 'Restarting'],
    ['stopping', 'stopped', 'Stopping']
  ])('maps the state %s to a chip', (state, chip, text) => {
    expect(sessionChip(state)).toEqual({ state: chip, text });
  });

  it('shows an unknown state with its own value', () => {
    expect(sessionChip('weird')).toEqual({ state: 'unknown', text: 'weird' });
  });

  const queue = { id: 'q1', status: 'Running' } as unknown as QueueDto;
  const session = { currentSequenceName: null, ownerQueueId: 'q1' };
  const monitor = (over: Record<string, unknown>) =>
    ({ running: true, current: null, upcoming: [], nothingScheduled: true, ...over }) as unknown as QueueMonitorDto;

  it('gives the text of the current work by the first rule that agrees (feature 239)', () => {
    expect(sessionActivity({ ...session, currentSequenceName: 'Help All' }, undefined, undefined)).toBe('Help All');
    expect(sessionActivity({ ...session, ownerQueueId: null }, queue, undefined)).toBe('No queue');
    expect(sessionActivity(session, undefined, undefined)).toBe('—');
    expect(sessionActivity(session, queue, monitor({ current: { sequenceName: 'Gift', sequenceId: 's', scheduleKind: 'OncePerRun' } }))).toBe('Gift');
    expect(sessionActivity(session, queue, monitor({}))).toBe('Nothing scheduled');
    expect(sessionActivity(session, queue, undefined)).toBe('Running');
  });

  it('gives the queue name only when the title does not contain it (feature 239)', () => {
    expect(queueNameLine({ name: 'Emulator 1', ownerQueueName: 'Farm' })).toBe('Farm');
    expect(queueNameLine({ name: 'Farm (emulator 1)', ownerQueueName: 'Farm' })).toBeNull();
    expect(queueNameLine({ name: 'Emulator 1', ownerQueueName: null })).toBeNull();
  });

  it('formats a valid date and shows a dash for an invalid one', () => {
    expect(startedText('2026-11-27T10:30:00Z', 'en-GB')).toMatch(/^\d{2}\/\d{2}\/\d{4}, \d{2}:\d{2}$/);
    expect(startedText('not a date', 'en-GB')).toBe('—');
    expect(startedText(null)).toBe('—');
  });
});
