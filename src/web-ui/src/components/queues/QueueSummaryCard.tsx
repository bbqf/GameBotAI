import React from 'react';
import type { QueueDetailDto } from '../../services/queues';
import { NotLiveBadge } from './NotLiveBadge';
import { queueSummaryRows } from './queueSummary';

export type QueueSummaryCardProps = {
  detail: QueueDetailDto;
  running: boolean;
  phone?: boolean;
  runStartedAt?: string | null;
};

/** The read-only card "Queue" with the main settings of the queue (feature 210). */
export const QueueSummaryCard: React.FC<QueueSummaryCardProps> = ({ detail, running, phone, runStartedAt }) => {
  const rows = queueSummaryRows(detail, { running, phone, runStartedAt });
  return (
    <section className="ui-card-block" aria-label="Queue" data-testid="queue-summary">
      <h3>Queue</h3>
      <dl className="ui-kv">
        {rows.map((row) => (
          <div className="ui-kv__row" key={row.label}>
            <dt className="ui-kv__label">{row.label}</dt>
            <dd className="ui-kv__value">{row.notLive ? <NotLiveBadge /> : row.value}</dd>
          </div>
        ))}
      </dl>
    </section>
  );
};
