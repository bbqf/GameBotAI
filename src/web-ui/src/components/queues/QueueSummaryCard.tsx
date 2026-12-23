import React from 'react';
import type { QueueDetailDto } from '../../services/queues';
import { DeviceMonitorLink } from './DeviceMonitorLink';
import { NotLiveBadge } from './NotLiveBadge';
import { queueSummaryRows, type QueueSummaryRow } from './queueSummary';

export type QueueSummaryCardProps = {
  detail: QueueDetailDto;
  running: boolean;
  phone?: boolean;
  runStartedAt?: string | null;
  /** The session of the run, from the monitor (feature 239). Without it, the Device value is text. */
  sessionId?: string | null;
  /** Opens the monitor of the emulator of the run (feature 239). */
  onOpenMonitor?: (sessionId: string) => void;
};

/** The read-only card "Queue" with the main settings of the queue (feature 210). */
export const QueueSummaryCard: React.FC<QueueSummaryCardProps> = ({ detail, running, phone, runStartedAt, sessionId, onOpenMonitor }) => {
  const rows = queueSummaryRows(detail, { running, phone, runStartedAt });
  const valueOf = (row: QueueSummaryRow): React.ReactNode => {
    const value = row.notLive ? <NotLiveBadge /> : row.value;
    if (!row.opensMonitor || !sessionId || !onOpenMonitor) return value;
    return (
      <DeviceMonitorLink value={row.notLive ? 'Not live' : row.value} sessionId={sessionId} queueId={detail.id} onOpen={onOpenMonitor}>
        {value}
      </DeviceMonitorLink>
    );
  };
  return (
    <section className="ui-card-block" aria-label="Queue" data-testid="queue-summary">
      <h3>Queue</h3>
      <dl className="ui-kv">
        {rows.map((row) => (
          <div className="ui-kv__row" key={row.label}>
            <dt className="ui-kv__label">{row.label}</dt>
            <dd className="ui-kv__value">{valueOf(row)}</dd>
          </div>
        ))}
      </dl>
    </section>
  );
};
