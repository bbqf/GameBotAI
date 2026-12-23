import React from 'react';
import { ListView, StatusChip } from '../ui';
import type { ListColumn, ListState } from '../ui';
import type { LayoutMode } from '../../hooks/useLayoutMode';
import type { MonitoredSessionDto, MonitoredSessionState } from '../../services/monitoringApi';
import type { QueueOverview } from '../../services/queueOverview';
import { NotLiveBadge } from '../queues/NotLiveBadge';
import { queueNameLine, sessionActivity, sessionChip } from './sessionView';
import './SessionList.css';

export type SessionListProps = {
  sessions: MonitoredSessionDto[];
  state?: ListState;
  onSelect: (id: string) => void;
  /** The default comes from the window size. */
  mode?: LayoutMode;
  /** The queues and monitors of the owner queues. Without it, the activity of a queue is not known. */
  overview?: QueueOverview;
};

export const SessionStateChip: React.FC<{ state: MonitoredSessionState }> = ({ state }) => (
  <StatusChip {...sessionChip(state)} testId="session-state" />
);

/** The mark that says the device check of the owner queue failed (feature 239). */
export const QueueCheckBadge: React.FC = () => <NotLiveBadge text="Queue check failed" testId="queue-check-chip" />;

const activityText = (s: MonitoredSessionDto, overview: QueueOverview | undefined): string => {
  const queue = overview?.queues.find((q) => q.id === s.ownerQueueId);
  return sessionActivity(s, queue, s.ownerQueueId ? overview?.monitors[s.ownerQueueId] : undefined);
};

const activity = (s: MonitoredSessionDto, overview: QueueOverview | undefined): React.ReactNode => (
  <>
    {activityText(s, overview)}
    {s.ownerQueueDeviceLiveness === 'not_live' && <> <QueueCheckBadge /></>}
  </>
);

const queueLine = (s: MonitoredSessionDto): React.ReactNode => {
  const line = queueNameLine(s);
  return line ? <span className="session-queue-line" title={line}>{line}</span> : null;
};

const columns = (overview: QueueOverview | undefined): ListColumn<MonitoredSessionDto>[] => [
  { id: 'name', header: 'Name', width: 'flex', render: (s) => <>{s.name}{queueLine(s)}</>, text: (s) => s.name },
  { id: 'state', header: 'State', width: 132, render: (s) => <SessionStateChip state={s.state} /> },
  {
    id: 'activity',
    header: 'Activity',
    width: 360,
    cellTestId: 'session-activity',
    render: (s) => activity(s, overview),
    text: (s) => activityText(s, overview)
  }
];

/** The list of all sessions with a state chip and the current work, on the shared list component. */
export const SessionList: React.FC<SessionListProps> = ({ sessions, state = 'ready', onSelect, mode, overview }) => (
  <ListView
    ariaLabel="Sessions"
    tableClassName="session-list"
    columns={columns(overview)}
    rows={sessions}
    getRowKey={(s) => s.id}
    onRowClick={(s) => onSelect(s.id)}
    rowTestId={(s) => `session-row-${s.id}`}
    openLabel={(s) => `Open ${s.name}`}
    state={state}
    mode={mode}
    phone={{
      title: (s) => s.name,
      chip: (s) => <SessionStateChip state={s.state} />,
      meta: (s) => (
        <>
          {queueLine(s)}
          {activity(s, overview)}
        </>
      )
    }}
  />
);
