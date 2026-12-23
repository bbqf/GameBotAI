import type { EntryState, QueueDetailDto } from '../../services/queues';
import { msToMinutes } from './deviceRecoveryForm';

/** One row of the read-only Queue card. `notLive` shows the "Not live" mark after the value. */
export type QueueSummaryRow = { label: string; value: string; notLive?: boolean; opensMonitor?: boolean };

export type QueueSummaryOptions = {
  /** True when the queue runs. A running queue shows the Device and Running since rows. */
  running: boolean;
  /** True for the phone card: only Emulator, Game, and Device. */
  phone?: boolean;
  /** The local start time of the run, for the Running since row. */
  runStartedAt?: string | null;
};

const onOff = (value: boolean | undefined): string => (value ? 'On' : 'Off');

const formatTime = (iso: string | null | undefined): string => {
  if (!iso) return '—';
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '—';
  return d.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
};

const recoveryText = (detail: Pick<QueueDetailDto, 'deviceRecovery'>): string => {
  const recovery = detail.deviceRecovery;
  if (!recovery || recovery.action !== 'reboot-instance') return 'Off';
  return `Reboot after ${msToMinutes(recovery.afterMs)} min, ${recovery.maxAttempts} tries`;
};

/** Gives the rows of the Queue card (feature 210). The function is pure. */
export const queueSummaryRows = (
  detail: Pick<
    QueueDetailDto,
    | 'emulatorSerial'
    | 'linkedGameName'
    | 'cycleExecution'
    | 'pauseWhenIdle'
    | 'idleThresholdSeconds'
    | 'smartScheduling'
    | 'smartSchedulingWindowMinutes'
    | 'resumeOnServiceStart'
    | 'deviceRecovery'
    | 'deviceLiveness'
    | 'health'
  >,
  options: QueueSummaryOptions,
): QueueSummaryRow[] => {
  const notLive = (detail.health?.deviceLiveness?.state ?? detail.deviceLiveness) === 'not_live';
  // The Device value opens the monitor of the emulator when the page has its session (feature 239).
  const device: QueueSummaryRow = notLive
    ? { label: 'Device', value: '', notLive: true, opensMonitor: true }
    : { label: 'Device', value: 'Live', opensMonitor: true };
  const emulator: QueueSummaryRow = { label: 'Emulator', value: detail.emulatorSerial || '—' };
  const game: QueueSummaryRow = { label: 'Game', value: detail.linkedGameName ?? '—' };
  if (options.phone) {
    return options.running ? [emulator, game, device] : [emulator, game];
  }
  const rows: QueueSummaryRow[] = [emulator];
  if (options.running) rows.push(device);
  rows.push(
    game,
    { label: 'Cycle', value: onOff(detail.cycleExecution) },
    { label: 'Pause when idle', value: detail.pauseWhenIdle ? `After ${detail.idleThresholdSeconds} s` : 'Off' },
    {
      label: 'Smart scheduling',
      value: detail.smartScheduling ? `On, ${detail.smartSchedulingWindowMinutes ?? 15} min window` : 'Off',
    },
    { label: 'Resume after restart', value: onOff(detail.resumeOnServiceStart) },
    { label: 'Device recovery', value: recoveryText(detail) },
  );
  if (options.running) rows.push({ label: 'Running since', value: formatTime(options.runStartedAt) });
  return rows;
};

/** The text of an entry state on a row of a running queue. */
export const ENTRY_STATE_TEXT: Record<EntryState, string> = {
  running: 'Running',
  queued: 'Queued',
  scheduled: 'Scheduled',
  idle: 'Waiting',
};

export type EntryDetailInput = {
  /** The schedule text from `scheduleSummary`. */
  summary: string;
  hasParameters: boolean;
  enabled: boolean;
  stale: boolean;
  /** The state from the monitor. Set only for a running queue. */
  state?: EntryState;
};

/** Gives the detail line of an entry row (feature 210). The function is pure. */
export const entryDetailLine = ({ summary, hasParameters, enabled, stale, state }: EntryDetailInput): string => {
  const parts = [summary];
  if (hasParameters) parts.push('parameters set');
  if (!enabled) parts.push('Off');
  if (stale) parts.push('stale');
  if (state) parts.push(ENTRY_STATE_TEXT[state]);
  return parts.join(' · ');
};
