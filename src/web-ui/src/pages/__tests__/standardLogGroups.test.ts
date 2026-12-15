import {
  DIRECT_RUNS_TITLE,
  NO_ERROR_MESSAGE,
  groupHeaderText,
  groupStandardLogs,
  standardDurationText,
  standardMessageText,
  standardNameText,
  standardResultChip
} from '../standardLogGroups';
import type { StandardLogEntryDto } from '../../services/executionLogsApi';

const entry = (overrides: Partial<StandardLogEntryDto>): StandardLogEntryDto => ({
  id: 'id',
  queueId: null,
  queueName: null,
  sequenceId: 's1',
  sequenceName: 'Collect',
  startedAtUtc: '2026-12-08T10:00:00Z',
  endedAtUtc: '2026-12-08T10:00:42Z',
  result: 'success',
  goalReached: false,
  message: null,
  origin: null,
  hasVerboseEntry: false,
  verboseRootId: null,
  ...overrides
});

describe('groupStandardLogs', () => {
  it('groups by queue id and puts the runs with no queue in the group "Direct runs"', () => {
    const groups = groupStandardLogs([
      entry({ id: 'a', queueId: 'q1', queueName: 'Farm' }),
      entry({ id: 'b' }),
      entry({ id: 'c', queueId: 'q1', queueName: 'Farm' })
    ]);

    expect(groups.map((g) => g.title)).toEqual(['Farm', DIRECT_RUNS_TITLE]);
    expect(groups[0].runs).toBe(2);
    expect(groups[1].queueId).toBeNull();
  });

  it('orders the groups by their newest run and the rows newest first', () => {
    const groups = groupStandardLogs([
      entry({ id: 'old-farm', queueId: 'q1', queueName: 'Farm', startedAtUtc: '2026-12-08T08:00:00Z' }),
      entry({ id: 'boss', queueId: 'q2', queueName: 'Boss', startedAtUtc: '2026-12-08T09:00:00Z' }),
      entry({ id: 'new-farm', queueId: 'q1', queueName: 'Farm', startedAtUtc: '2026-12-08T10:00:00Z' })
    ]);

    expect(groups.map((g) => g.title)).toEqual(['Farm', 'Boss']);
    expect(groups[0].entries.map((e) => e.id)).toEqual(['new-farm', 'old-farm']);
  });

  it('counts a cancelled run as failed in the header text', () => {
    const groups = groupStandardLogs([
      ...Array.from({ length: 10 }, (_, i) => entry({ id: `ok-${i}`, queueId: 'q1', queueName: 'Farm' })),
      entry({ id: 'bad', queueId: 'q1', queueName: 'Farm', result: 'failure' }),
      entry({ id: 'stop', queueId: 'q1', queueName: 'Farm', result: 'cancelled' })
    ]);

    expect(groupHeaderText(groups[0])).toBe('Farm · 12 runs · 2 failed');
  });

  it('omits the failed count when no run failed and uses the singular for one run', () => {
    const groups = groupStandardLogs([entry({ id: 'a', queueId: 'q1', queueName: 'Farm' })]);

    expect(groupHeaderText(groups[0])).toBe('Farm · 1 run');
  });
});

describe('standard log row text', () => {
  it('shows "No error message" for a failed run with no message', () => {
    expect(standardMessageText(entry({ result: 'failure', message: null }))).toBe(NO_ERROR_MESSAGE);
    expect(standardMessageText(entry({ result: 'failure', message: 'Image not found.' }))).toBe('Image not found.');
  });

  it('shows the message of a cancelled run and no text for success or running', () => {
    expect(standardMessageText(entry({ result: 'cancelled', message: 'Stopped.' }))).toBe('Stopped.');
    expect(standardMessageText(entry({ result: 'success' }))).toBe('');
    expect(standardMessageText(entry({ result: 'running' }))).toBe('');
  });

  it('gives the chip text and state of each result', () => {
    expect(standardResultChip(entry({ result: 'running' }))).toEqual({ state: 'running', text: 'Running' });
    expect(standardResultChip(entry({ result: 'success' }))).toEqual({ state: 'done', text: 'Done' });
    expect(standardResultChip(entry({ result: 'success', goalReached: true }))).toEqual({ state: 'goal', text: 'Goal reached' });
    expect(standardResultChip(entry({ result: 'failure' }))).toEqual({ state: 'failed', text: 'Failed' });
    expect(standardResultChip(entry({ result: 'cancelled' }))).toEqual({ state: 'paused', text: 'Cancelled' });
  });

  it('gives the duration of a finished run and nothing for an open run', () => {
    expect(standardDurationText(entry({}))).toBe('42 s');
    expect(standardDurationText(entry({ endedAtUtc: '2026-12-08T10:03:05Z' }))).toBe('3 min 5 s');
    expect(standardDurationText(entry({ endedAtUtc: null, result: 'running' }))).toBe('');
  });
});

describe('emulator entries (feature 234)', () => {
  it('names the row Emulator and always shows the message', () => {
    const e = entry({ kind: 'emulator', sequenceName: null, result: 'success', message: 'Settings of Monday: memory 2048 -> 4096.' });
    expect(standardNameText(e)).toBe('Emulator');
    expect(standardMessageText(e)).toBe('Settings of Monday: memory 2048 -> 4096.');
    expect(standardMessageText(entry({ kind: 'emulator', result: 'failure', message: null }))).toBe(NO_ERROR_MESSAGE);
  });
});
