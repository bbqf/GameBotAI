import React, { useState } from 'react';
import type { QueueDetailDto, QueueMonitorDto } from '../../services/queues';
import { buildQueueActivity } from './queueActivity';
import { Button, PageHeader, RowActionMenu, type RowAction } from '../ui';
import { queueChipState, queueStatusInput } from './queueStatus';
import { QueuePauseControls } from './QueuePauseControls';
import { QueueMonitor } from './QueueMonitor';
import { QueueSummaryCard } from './QueueSummaryCard';
import { RunningQueueControls, useQueueHealth } from './RunningQueueControls';
import './QueueDetail.css';

export type QueueDetailProps = {
  detail: QueueDetailDto;
  /** The messages of the page: the result of an action, or an error. */
  messages?: React.ReactNode;
  /** The Sequences card. */
  sequences: React.ReactNode;
  /** The Template card. */
  template: React.ReactNode;
  /** Change this value to read the waiting template changes again. */
  templateRefreshKey?: number;
  onBack: () => void;
  onSettings: () => void;
  onStart: () => void;
  onStop: () => void;
  onDuplicate: () => void;
  onReloadFromTemplate: () => void;
  onUnlinkGame: () => void;
  onDelete: () => void;
  /** Called after a pause call, a resume call, or an apply of template changes. */
  onChanged: () => void;
  /** Called when the operator leaves the ended monitor. */
  onReturnToEditor: () => void;
  /** Opens the monitor of the emulator of the run (feature 239). */
  onOpenMonitor?: (sessionId: string) => void;
};

/**
 * The detail page of a queue (feature 210): the header with the state actions and the menu, the card "Now running" (a
 * running queue), the Sequences card in the main column, and the Queue and Template cards in the side column.
 */
export const QueueDetail: React.FC<QueueDetailProps> = ({
  detail,
  messages,
  sequences,
  template,
  templateRefreshKey,
  onBack,
  onSettings,
  onStart,
  onStop,
  onDuplicate,
  onReloadFromTemplate,
  onUnlinkGame,
  onDelete,
  onChanged,
  onReturnToEditor,
  onOpenMonitor,
}) => {
  const running = detail.status === 'Running';
  const { health, read } = useQueueHealth(detail.id, running);
  // The last monitor snapshot of the running queue. The header status and the Queue card read it.
  const [monitor, setMonitor] = useState<QueueMonitorDto | null>(null);
  const snapshot = running ? monitor : null;
  const status = queueStatusInput(detail, running ? health : null);

  const changed = () => {
    read();
    onChanged();
  };

  const menu: RowAction[] = [
    { id: 'duplicate', label: 'Duplicate', ariaLabel: `Duplicate ${detail.name}`, icon: 'duplicate', onSelect: onDuplicate },
  ];
  if (detail.linkedTemplateId) {
    menu.push({ id: 'reload', label: 'Reload from template', icon: 'reload', disabled: running, onSelect: onReloadFromTemplate });
  }
  if (detail.linkedGameId) {
    menu.push({ id: 'unlink', label: 'Unlink game', icon: 'unlink', disabled: running, onSelect: onUnlinkGame });
  }
  menu.push({ id: 'delete', label: 'Delete', ariaLabel: `Delete ${detail.name}`, icon: 'delete', tone: 'danger', disabled: running, onSelect: onDelete });

  const actions = (
    <>
      <Button icon="settings" onClick={onSettings}>Settings</Button>
      {running ? (
        <>
          <QueuePauseControls variant="button" queueId={detail.id} health={health} onChanged={changed} />
          <Button variant="danger-outline" icon="stop" onClick={onStop}>Stop</Button>
        </>
      ) : (
        <Button variant="primary" icon="play" onClick={onStart}>Start</Button>
      )}
      <RowActionMenu label={`More actions for ${detail.name}`} actions={menu} />
    </>
  );

  return (
    <section className="queue-detail-page" aria-label="Queue detail">
      <PageHeader
        onBack={onBack}
        title={detail.name}
        status={queueChipState(status, snapshot)}
        actions={actions}
      />
      <div className="ui-message-area">
        {messages}
        {running && (
          <RunningQueueControls
            queueId={detail.id}
            health={health}
            hasTemplate={Boolean(detail.linkedTemplateId)}
            refreshKey={templateRefreshKey}
            recoveryOn={detail.deviceRecovery?.action === 'reboot-instance'}
            onChanged={changed}
          />
        )}
      </div>

      <div className="ui-detail-grid queue-detail">
        <div className="queue-detail__main">
          {running && (
            <QueueMonitor
              queueId={detail.id}
              onReturnToEditor={onReturnToEditor}
              onSnapshot={setMonitor}
              activity={buildQueueActivity(status, snapshot)}
              onOpenMonitor={onOpenMonitor}
            />
          )}
          {sequences}
        </div>
        <div className="ui-detail-side">
          <QueueSummaryCard detail={{ ...detail, health: health ?? detail.health }} running={running}
            runStartedAt={monitor?.runStartedAt ?? null}
            sessionId={snapshot?.sessionId}
            onOpenMonitor={onOpenMonitor}
          />
          {template}
        </div>
      </div>
    </section>
  );
};
