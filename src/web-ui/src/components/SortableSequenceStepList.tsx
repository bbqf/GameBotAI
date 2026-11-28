import React from 'react';
import { SortableContext, verticalListSortingStrategy } from '@dnd-kit/sortable';
import { SortableStepItem } from './SortableStepItem';
import { DropIndicator, dropIndicatorBefore } from './DropIndicator';
import { StepRow } from './steps/StepRow';
import type { StepListItem } from './steps/stepListTypes';

type SortableSequenceStepListProps = {
  items: StepListItem[];
  disabled?: boolean;
  emptyMessage?: string;
  activeId?: string | null;
  overId?: string | null;
};

export const SortableSequenceStepList: React.FC<SortableSequenceStepListProps> = ({
  items,
  disabled,
  emptyMessage = 'No steps added yet.',
  activeId,
  overId,
}) => {
  const ids = items.map((item) => item.id);
  const indicatorBefore = dropIndicatorBefore(ids, activeId ?? null, overId ?? null);

  if (items.length === 0) {
    return <div className="step-list"><div className="empty-state">{emptyMessage}</div></div>;
  }

  return (
    <div className="step-list" data-testid="step-list">
      <SortableContext items={ids} strategy={verticalListSortingStrategy}>
        {items.map((item, index) => (
          <React.Fragment key={item.id}>
            {indicatorBefore === index && <DropIndicator />}
            <SortableStepItem id={item.id} scopeId="root" disabled={disabled}>
              {(handle) => {
                const row = (
                  <StepRow
                    id={item.id}
                    number={item.number}
                    kind={item.kind}
                    icon={item.icon}
                    title={item.title}
                    detail={item.detail}
                    selected={item.selected}
                    editDisabled={item.editDisabled}
                    disabled={disabled}
                    dragHandle={handle}
                    onEdit={item.onEdit}
                    onDuplicate={item.onDuplicate}
                    menu={item.menu}
                  />
                );
                return item.renderBlock ? item.renderBlock(row) : row;
              }}
            </SortableStepItem>
          </React.Fragment>
        ))}
        {indicatorBefore === items.length && <DropIndicator />}
      </SortableContext>
    </div>
  );
};
