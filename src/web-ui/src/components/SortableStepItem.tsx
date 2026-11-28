import React from 'react';
import { useSortable } from '@dnd-kit/sortable';
import { CSS } from '@dnd-kit/utilities';
import type { StepDragData } from '../types/stepEntry';
import { Icon } from './ui/Icon';
import './steps/steps.css';

type SortableStepItemProps = {
  id: string;
  scopeId: string;
  disabled?: boolean;
  /** Gets the drag handle. The step row puts it in its first column. */
  children: (handle: React.ReactNode) => React.ReactNode;
};

export const SortableStepItem: React.FC<SortableStepItemProps> = ({ id, scopeId, disabled, children }) => {
  const data: StepDragData = { scopeId, type: 'step' };
  const { attributes, listeners, setNodeRef, transform, transition, isDragging } = useSortable({
    id,
    data,
    disabled,
  });

  // The transform and the transition come from the drag library, so they stay inline.
  const style: React.CSSProperties = {
    transform: transform ? CSS.Translate.toString(transform) : undefined,
    transition,
    opacity: isDragging ? 0.4 : undefined,
  };

  const handle = (
    <span
      className={`step-row__handle${disabled ? ' step-row__handle--disabled' : ''}`}
      aria-label="Drag to reorder"
      title="Drag to reorder"
      {...attributes}
      {...listeners}
    >
      <Icon name="drag" size={18} />
    </span>
  );

  return (
    <div ref={setNodeRef} style={style} className="sortable-step-item">
      {children(handle)}
    </div>
  );
};
