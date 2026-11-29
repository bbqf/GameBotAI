import React from 'react';
import { RunningSessionDto } from '../../services/sessionsApi';
import { StatusChip } from '../../components/ui/StatusChip';
import { sessionStatusChip } from '../../pages/settingsText';
import './RunDetails.css';

export type RunDetailsProps = {
  loading?: boolean;
  session?: RunningSessionDto;
  gameName?: string;
};

const formatDate = (value?: string) => {
  if (!value) return '—';
  const dt = new Date(value);
  if (Number.isNaN(dt.getTime())) return '—';
  return dt.toLocaleString();
};

export const RunDetails: React.FC<RunDetailsProps> = ({ loading, session, gameName }) => {
  if (loading) {
    return (
      <div className="run-details run-details--loading" aria-busy="true" aria-label="Run details loading">
        <div className="run-details__header">
          <div className="skeleton-line skeleton-line--wide" />
          <div className="skeleton-line" style={{ width: 120 }} />
        </div>
        <div className="run-details__skeleton">
          <div className="skeleton-line" />
          <div className="skeleton-line" />
          <div className="skeleton-line" />
          <div className="skeleton-line skeleton-line--wide" />
        </div>
      </div>
    );
  }

  if (!session) {
    return <div className="form-hint">Select a running session to see details.</div>;
  }

  // The shared key-value block (rule P3): the muted label on the left, the value on the right.
  const rows: Array<[string, React.ReactNode]> = [
    ['Session', <span key="v" className="run-details__mono">{session.sessionId}</span>],
    // The shared chip, the same as in the session row (feature 212).
    ['Status', <StatusChip key="v" {...sessionStatusChip(session.status)} testId="run-details-status" />],
    ['Game', gameName || session.gameId],
    ['Device', <span key="v" className="run-details__mono">{session.emulatorId || '—'}</span>],
    ['Started', formatDate(session.startedAtUtc)],
    ['Last heartbeat', formatDate(session.lastHeartbeatUtc)]
  ];
  return (
    <dl className="ui-kv run-details" aria-label="Run details">
      {rows.map(([label, value]) => (
        <div className="ui-kv__row" key={label}>
          <dt className="ui-kv__label">{label}</dt>
          <dd className="ui-kv__value">{value}</dd>
        </div>
      ))}
    </dl>
  );
};
