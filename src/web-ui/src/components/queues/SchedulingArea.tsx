import React from 'react';
import { useDroppable } from '@dnd-kit/core';
import { SortableContext, verticalListSortingStrategy } from '@dnd-kit/sortable';
import { DropIndicator, dropIndicatorBefore } from '../DropIndicator';
import { ScheduleType } from '../../services/queueTemplates';
import { SchedulingSequenceCard } from './SchedulingSequenceCard';
import { AREA_LABELS, SchedulingAreaId, SchedulingCard } from './schedulingAreas';
import type { RunNextSupport } from './runNext';

type SchedulingAreaProps = {
  areaId: SchedulingAreaId;
  cards: SchedulingCard[];
  disabled?: boolean;
  activeId?: string | null;
  overId?: string | null;
  onRemove: (entryId: string) => void;
  onReassign: (entryId: string, scheduleType: ScheduleType) => void;
  onToggleEnabled?: (entryId: string, enabled: boolean) => void;
  /** Run next of each row (feature 184). Left out, the rows show no Run next button. */
  runNext?: RunNextSupport;
  /** The entry that the side panel edits. Its row shows as selected. */
  editingEntryId?: string | null;
  onEdit?: (entryId: string) => void;
};

export const EMPTY_HINT = 'Drop a sequence here.';

/** A titled group of the Sequences card (feature 210): the entry rows, or a drop zone when the group is empty. */
export const SchedulingArea: React.FC<SchedulingAreaProps> = ({
  areaId,
  cards,
  disabled,
  activeId,
  overId,
  onRemove,
  onReassign,
  onToggleEnabled,
  runNext,
  editingEntryId,
  onEdit,
}) => {
  const label = AREA_LABELS[areaId];
  // The area itself is a droppable so empty areas can receive a dragged card.
  const { setNodeRef, isOver } = useDroppable({ id: areaId, data: { areaId, isArea: true } });
  const ids = cards.map((c) => c.entryId);
  const indicatorBefore = dropIndicatorBefore(ids, activeId ?? null, overId ?? null);

  return (
    <section
      ref={setNodeRef}
      className={`queue-group scheduling-area scheduling-area--${areaId}${isOver ? ' scheduling-area--over' : ''}`}
      aria-label={label}
      data-area={areaId}
    >
      <h4 className="queue-group__title scheduling-area__heading">{label}</h4>
      <div className="reorderable-list queue-group__list">
        {cards.length === 0 ? (
          <div className="queue-group__empty">{EMPTY_HINT}</div>
        ) : (
          <SortableContext items={ids} strategy={verticalListSortingStrategy}>
            {cards.map((card, index) => (
              <React.Fragment key={card.entryId}>
                {indicatorBefore === index && <DropIndicator />}
                <SchedulingSequenceCard
                  card={card}
                  areaId={areaId}
                  disabled={disabled}
                  selected={editingEntryId === card.entryId}
                  onEdit={onEdit}
                  onRemove={onRemove}
                  onReassign={onReassign}
                  onToggleEnabled={onToggleEnabled}
                  runNext={runNext}
                />
              </React.Fragment>
            ))}
            {indicatorBefore === cards.length && <DropIndicator />}
          </SortableContext>
        )}
      </div>
    </section>
  );
};
