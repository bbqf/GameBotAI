import React from 'react';
import { useSortable } from '@dnd-kit/sortable';
import { CSS } from '@dnd-kit/utilities';
import { ScheduleType } from '../../services/queueTemplates';
import { AREA_LABELS, CANONICAL_AREA_ORDER, scheduleTypeForArea, SchedulingAreaId, SchedulingCard } from './schedulingAreas';
import { describeRunNext, RunNextSupport } from './runNext';
import { timerModeOf } from './EntrySettingsPanel';
import { scheduleSummary } from './scheduleSummary';
import { entryDetailLine } from './queueSummary';
import { Icon, IconButton, RowActionMenu, Toggle, type RowAction } from '../ui';

type SchedulingSequenceCardProps = {
  card: SchedulingCard;
  areaId: SchedulingAreaId;
  disabled?: boolean;
  /** True while the side panel edits this entry. The row shows as selected. */
  selected?: boolean;
  /** Open the side panel for this entry. */
  onEdit?: (entryId: string) => void;
  /** Ask to remove the entry. The owner of the list opens the confirmation. */
  onRemove: (entryId: string) => void;
  /** Move the card to the group of another schedule type (the item "Move to <group>" of the menu). */
  onReassign: (entryId: string, scheduleType: ScheduleType) => void;
  /** Toggle whether this entry runs during a queue run (persisted to the template on save). */
  onToggleEnabled?: (entryId: string, enabled: boolean) => void;
  /**
   * Run next (feature 184). The row shows the Run next icon button, with the reason as text when it is off. Left out,
   * the row shows no Run next button.
   */
  runNext?: RunNextSupport;
};

/**
 * One entry of the Sequences card (feature 210): the handle, the switch, the name with a detail line, Run next, Edit, and
 * the menu with "Move to <group>" and Remove. The row is 56 px high.
 */
export const SchedulingSequenceCard: React.FC<SchedulingSequenceCardProps> = ({
  card,
  areaId,
  disabled,
  selected = false,
  onEdit,
  onRemove,
  onReassign,
  onToggleEnabled,
  runNext,
}) => {
  const { attributes, listeners, setNodeRef, transform, transition, isDragging } = useSortable({
    id: card.entryId,
    data: { areaId },
    disabled,
  });

  const style: React.CSSProperties = {
    transform: transform ? CSS.Translate.toString(transform) : undefined,
    transition,
    opacity: isDragging ? 0.4 : undefined,
  };

  const schedule = card.schedule;
  const label = card.label;
  const enabled = card.enabled;
  // Feature 184: Run next. Only an editor that passes the support shows it.
  const runNextView = runNext ? describeRunNext(runNext, card.entryId, enabled) : null;
  const isScheduled = areaId === 'scheduled';
  const entryState = runNext?.queueRunning ? runNext.states?.[card.entryId] : undefined;
  const detail = entryDetailLine({
    summary: scheduleSummary({ ...schedule, timerMode: isScheduled ? timerModeOf(schedule) : undefined }),
    hasParameters: (schedule.parameterValues?.length ?? 0) > 0,
    enabled,
    stale: card.stale,
    state: entryState,
  });

  const menu: RowAction[] = [
    ...CANONICAL_AREA_ORDER.filter((id) => id !== areaId).map((id) => ({
      id: `move-${id}`,
      label: `Move to ${AREA_LABELS[id]}`,
      icon: 'drag' as const,
      disabled,
      onSelect: () => onReassign(card.entryId, scheduleTypeForArea(id)),
    })),
    { id: 'remove', label: 'Remove', ariaLabel: `Remove ${label}`, icon: 'remove', tone: 'danger', disabled, onSelect: () => onRemove(card.entryId) },
  ];

  const classes = ['queue-entry-row'];
  if (!enabled) classes.push('queue-entry-row--off');
  if (selected) classes.push('queue-entry-row--selected');
  if (entryState === 'running') classes.push('queue-entry-row--running');

  return (
    <div
      ref={setNodeRef}
      style={style}
      className={classes.join(' ')}
      data-testid="queue-entry"
      data-enabled={enabled}
    >
      <span
        className={`queue-entry-row__handle${disabled ? ' queue-entry-row__handle--off' : ''}`}
        aria-label="Drag to reorder"
        title="Drag to reorder"
        {...attributes}
        {...listeners}
      >
        <Icon name="drag" />
      </span>

      <Toggle
        checked={enabled}
        disabled={disabled || !onToggleEnabled}
        hideLabel
        label={`${enabled ? 'Disable' : 'Enable'} ${label}`}
        onChange={(next) => onToggleEnabled?.(card.entryId, next)}
      />

      <span className="queue-entry-row__text">
        <span className="queue-entry-row__name" title={label}>{label}</span>
        <span className="queue-entry-row__detail" data-testid="schedule-summary" title={detail}>{detail}</span>
      </span>

      {/* Feature 210: the detail line shows the running, queued, and scheduled states, so the note shows only other reasons. */}
      {runNextView?.note && !(entryState === 'running' || entryState === 'queued' || entryState === 'scheduled') && (
        <span className="queue-entry-row__note" role="status">{runNextView.note}</span>
      )}
      {runNextView && (
        <IconButton
          icon="runNext"
          label={`Run next ${label}`}
          title={runNextView.tooltip}
          disabled={disabled || !runNextView.enabled}
          onClick={() => runNext?.onRunNext?.(card.entryId)}
        />
      )}

      <IconButton
        icon="edit"
        label={`Edit ${label}`}
        title="Edit"
        disabled={disabled}
        ariaExpanded={selected}
        onClick={() => onEdit?.(card.entryId)}
      />

      <RowActionMenu label={`More actions for ${label}`} actions={menu} />
    </div>
  );
};
