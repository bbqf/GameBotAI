import React from 'react';
import type { QueueMonitorDto, QueueMonitorItemDto } from '../../services/queues';
import { Button } from '../ui';
import { describeNow } from './queueActivity';
import { hasRunningSequence } from './queueStatus';
import { DeviceMonitorLink } from './DeviceMonitorLink';
import './QueueMonitor.css';

export type NowRunningCardProps = {
  /** The monitor snapshot. Undefined while the first read runs. */
  snapshot?: QueueMonitorDto;
  /** The text of a failed read. It shows when there is no snapshot. */
  error?: string;
  /** Called when the operator returns to the editor from the ended state. */
  onReturnToEditor?: () => void;
  /** True for the phone card: it also shows the last result. */
  phone?: boolean;
  /** The activity text of the queue (feature 239). It names a failure-policy pause and a wait for the device. */
  activity?: string;
  /** Opens the monitor of the emulator that this run holds (feature 239). Without it, the Device value is text. */
  onOpenMonitor?: (sessionId: string) => void;
};

/** The activity texts that replace the "Now" text when no sequence runs. */
const BLOCKED_ACTIVITY = ['Paused after failures', 'Waiting for the device'];

const formatDateTime = (iso: string | null): string => {
  if (!iso) return '';
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '';
  return d.toLocaleString([], { month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit' });
};

const formatClock = (iso: string | null | undefined): string => {
  if (!iso) return '';
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '';
  return d.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
};

const itemName = (item: QueueMonitorItemDto): string =>
  item.sequenceName ?? `Unknown sequence${item.stale ? ' (stale)' : ''}`;

const itemTiming = (item: QueueMonitorItemDto): string => {
  if (item.expectedAt) return formatDateTime(item.expectedAt);
  if (item.relativeLabel) return item.relativeLabel;
  return '';
};

/**
 * The card "Now running" (feature 210). It shows the monitor snapshot of a running queue: what runs now, the start time,
 * the device, and the up next list. When the run has ended, it shows the last result and the way back to the editor.
 */
export const NowRunningCard: React.FC<NowRunningCardProps> = ({ snapshot, error, onReturnToEditor, phone, activity, onOpenMonitor }) => {
  if (error && !snapshot) {
    return (
      <section className="ui-card-block queue-monitor" data-testid="queue-monitor" aria-label="Now running">
        <div className="form-error" role="alert">{error}</div>
      </section>
    );
  }
  if (!snapshot) {
    return (
      <section className="ui-card-block queue-monitor" data-testid="queue-monitor" aria-label="Now running">
        Loading…
      </section>
    );
  }

  if (!snapshot.running) {
    return (
      <section className="ui-card-block queue-monitor" data-testid="queue-monitor" aria-label="Now running">
        <div className="queue-monitor-ended" data-testid="monitor-ended" role="status">
          <h3>Run ended</h3>
          {snapshot.lastOutcome ? (
            <p>
              <span className={`monitor-outcome monitor-outcome-${snapshot.lastOutcome.status}`}>{snapshot.lastOutcome.status}</span>
              {' — '}
              {snapshot.lastOutcome.summary}
            </p>
          ) : (
            <p>The queue is not running.</p>
          )}
          <div className="queue-monitor-actions">
            {onReturnToEditor && <Button onClick={onReturnToEditor}>Back to editor</Button>}
            <a href="#/execution">See Execution logs</a>
          </div>
        </div>
      </section>
    );
  }

  const waiting = !snapshot.current && snapshot.upcoming.find((i) => i.relativeLabel === 'waiting' && i.expectedAt);
  const blocked = !hasRunningSequence(snapshot) && activity && BLOCKED_ACTIVITY.includes(activity) ? activity : null;
  // A queue that only waits for a later time is idle, not running (feature 239).
  const stateWord = snapshot.hasDueWork === false ? 'Idle' : 'Running';

  return (
    <section className="ui-card-block queue-monitor" data-testid="queue-monitor" aria-label="Now running">
      <div className="queue-monitor-header">
        <h3>Now running</h3>
        {snapshot.cycleExecution && <span className="monitor-badge">cycling</span>}
        {/* Feature 189: the window of the stored queue. The reason of each item already shows a postponement. */}
        {snapshot.smartScheduling?.enabled && (
          <span className="monitor-badge" data-testid="monitor-smart-scheduling">
            Smart scheduling: {snapshot.smartScheduling.windowMinutes} min
          </span>
        )}
      </div>

      <dl className="ui-kv">
        <div className="ui-kv__row queue-monitor-now" data-testid="monitor-now">
          <dt className="ui-kv__label">Now</dt>
          <dd className="ui-kv__value queue-monitor-now__value" data-testid={phone ? 'queue-now' : undefined}>
            {blocked ? <span className="monitor-current monitor-idle">{blocked}</span> : phone ? describeNow(snapshot) : (<>
            {snapshot.current ? (
              snapshot.current.scheduleKind === 'IdlePause' ? (
                // Idle-pause (feature 073): the game is intentionally backed out. Show a paused state with the resume time.
                <span className="monitor-current monitor-idle-paused" data-testid="monitor-idle-paused">
                  <strong>Idle Pause</strong>
                  <span className="monitor-reason">
                    Game paused{snapshot.current.expectedAt ? ` — resumes at ${formatDateTime(snapshot.current.expectedAt)}` : ''}
                  </span>
                </span>
              ) : (
                <span className="monitor-current">
                  <strong>{itemName(snapshot.current)}</strong>
                  <span className="monitor-reason">{snapshot.current.reason}</span>
                </span>
              )
            ) : waiting ? (
              <span className="monitor-current monitor-idle">{stateWord} — waiting until {formatDateTime(waiting.expectedAt)}</span>
            ) : snapshot.nothingScheduled ? (
              <span className="monitor-current monitor-idle">{stateWord} — nothing scheduled</span>
            ) : (
              <span className="monitor-current monitor-idle">Running</span>
            )}
            </>)}
          </dd>
        </div>
        {snapshot.runStartedAt && (
          <div className="ui-kv__row">
            <dt className="ui-kv__label">Started</dt>
            <dd className="ui-kv__value">{formatClock(snapshot.runStartedAt)}</dd>
          </div>
        )}
        {/* Feature 079: several queues can run at once, each on its own emulator, so name the device this run holds. */}
        {snapshot.deviceSerial && (
          <div className="ui-kv__row">
            <dt className="ui-kv__label">Device</dt>
            <dd className="ui-kv__value" data-testid="monitor-device" title="Emulator this run holds">
              {snapshot.sessionId && onOpenMonitor ? (
                <DeviceMonitorLink value={snapshot.deviceSerial} sessionId={snapshot.sessionId} queueId={snapshot.queueId} onOpen={onOpenMonitor} />
              ) : snapshot.deviceSerial}
            </dd>
          </div>
        )}
        {phone && snapshot.lastOutcome && (
          <div className="ui-kv__row" data-testid="queue-last-outcome">
            <dt className="ui-kv__label">Last result</dt>
            <dd className="ui-kv__value">
              {snapshot.lastOutcome.status}
              {snapshot.lastOutcome.summary ? ` - ${snapshot.lastOutcome.summary}` : ''}
            </dd>
          </div>
        )}
      </dl>

      {snapshot.nothingScheduled ? (
        <div className="queue-monitor-empty" data-testid="monitor-nothing">Nothing scheduled.</div>
      ) : (
        <div className="queue-monitor-upcoming">
          <span className="monitor-label">Up next</span>
          {snapshot.upcoming.length === 0 ? (
            <div className="queue-monitor-empty">Nothing up next.</div>
          ) : (
            <ul>
              {snapshot.upcoming.map((item) => (
                <li key={`${item.order}-${item.sequenceId}`} data-testid="monitor-upcoming-item" className={item.stale ? 'monitor-stale' : undefined}>
                  <span className="monitor-seq">{itemName(item)}</span>
                  <span className="monitor-reason">{item.reason}</span>
                  <span className="monitor-when">{itemTiming(item)}</span>
                  {item.repeats && <span className="monitor-badge" title="Repeats each cycle">repeats</span>}
                </li>
              ))}
            </ul>
          )}
        </div>
      )}
    </section>
  );
};
