import { entryDetailLine, queueSummaryRows } from '../queueSummary';

const base = {
  emulatorSerial: 'emulator-5554',
  linkedGameName: null,
  cycleExecution: false,
  pauseWhenIdle: false,
  idleThresholdSeconds: 30,
  smartScheduling: false,
  smartSchedulingWindowMinutes: 15,
  resumeOnServiceStart: false,
  deviceRecovery: null,
};

const valueOf = (rows: { label: string; value: string }[], label: string) => rows.find((r) => r.label === label)?.value;

describe('queueSummaryRows', () => {
  it('gives the stopped rows with the off values', () => {
    const rows = queueSummaryRows(base as any, { running: false });
    expect(rows.map((r) => r.label)).toEqual([
      'Emulator', 'Game', 'Cycle', 'Pause when idle', 'Smart scheduling', 'Resume after restart', 'Device recovery',
    ]);
    expect(valueOf(rows, 'Game')).toBe('—');
    expect(valueOf(rows, 'Cycle')).toBe('Off');
    expect(valueOf(rows, 'Pause when idle')).toBe('Off');
    expect(valueOf(rows, 'Smart scheduling')).toBe('Off');
    expect(valueOf(rows, 'Device recovery')).toBe('Off');
  });

  it('gives the on values', () => {
    const rows = queueSummaryRows(
      {
        ...base,
        linkedGameName: 'Pocket',
        cycleExecution: true,
        pauseWhenIdle: true,
        idleThresholdSeconds: 45,
        smartScheduling: true,
        smartSchedulingWindowMinutes: 20,
        resumeOnServiceStart: true,
        deviceRecovery: { action: 'reboot-instance', afterMs: 300000, maxAttempts: 2, cooldownMs: 180000 },
      } as any,
      { running: false },
    );
    expect(valueOf(rows, 'Game')).toBe('Pocket');
    expect(valueOf(rows, 'Cycle')).toBe('On');
    expect(valueOf(rows, 'Pause when idle')).toBe('After 45 s');
    expect(valueOf(rows, 'Smart scheduling')).toBe('On, 20 min window');
    expect(valueOf(rows, 'Resume after restart')).toBe('On');
    expect(valueOf(rows, 'Device recovery')).toBe('Reboot after 5 min, 2 tries');
  });

  it('adds the running rows', () => {
    const rows = queueSummaryRows(base as any, { running: true, runStartedAt: '2026-01-01T12:00:00+00:00' });
    expect(rows.map((r) => r.label)).toContain('Device');
    expect(rows.map((r) => r.label)).toContain('Running since');
    expect(valueOf(rows, 'Device')).toBe('Live');
  });

  it('marks a device that is not live', () => {
    const rows = queueSummaryRows({ ...base, deviceLiveness: 'not_live' } as any, { running: true });
    expect(rows.find((r) => r.label === 'Device')?.notLive).toBe(true);
  });

  it('gives the phone rows', () => {
    expect(queueSummaryRows(base as any, { running: false, phone: true }).map((r) => r.label)).toEqual(['Emulator', 'Game']);
    expect(queueSummaryRows(base as any, { running: true, phone: true }).map((r) => r.label)).toEqual(['Emulator', 'Game', 'Device']);
  });
});

describe('entryDetailLine', () => {
  const input = { summary: 'Once each run', hasParameters: false, enabled: true, stale: false };

  it('gives the schedule text alone', () => {
    expect(entryDetailLine(input)).toBe('Once each run');
  });

  it('adds each part', () => {
    expect(entryDetailLine({ ...input, hasParameters: true, enabled: false, stale: true })).toBe(
      'Once each run · parameters set · Off · stale',
    );
  });

  it.each([
    ['running', 'Running'],
    ['queued', 'Queued'],
    ['scheduled', 'Scheduled'],
    ['idle', 'Waiting'],
  ] as const)('adds the state %s', (state, text) => {
    expect(entryDetailLine({ ...input, state })).toBe(`Once each run · ${text}`);
  });
});
