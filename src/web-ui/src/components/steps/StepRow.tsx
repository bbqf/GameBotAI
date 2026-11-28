import React from 'react';
import { Icon } from '../ui/Icon';
import { IconButton } from '../ui/IconButton';
import { RowActionMenu } from '../ui/RowActionMenu';
import type { IconName } from '../ui/icons';
import type { RowAction } from '../ui/types';
import './steps.css';

export type StepKind = 'action' | 'loop' | 'if' | 'break';

export type StepRowProps = {
  id: string;
  /** The number of the step, for example "2.1". */
  number: string;
  kind: StepKind;
  icon: IconName;
  title: string;
  detail?: string;
  selected?: boolean;
  disabled?: boolean;
  /** Switches Edit off, for a step that has no panel. */
  editDisabled?: boolean;
  /** The handle element with the drag listeners. A row with no drag has an empty place. */
  dragHandle?: React.ReactNode;
  onEdit: () => void;
  onDuplicate: () => void;
  /** The items of the "more" menu: Move up, Move down, other items, and Delete. */
  menu: RowAction[];
  testId?: string;
};

export type StepMenuOptions = {
  canUp: boolean;
  canDown: boolean;
  onUp: () => void;
  onDown: () => void;
  onDelete: () => void;
  /** Items between Move down and Delete, for example "Add else". */
  extra?: RowAction[];
};

/** The menu of a step row: Move up, Move down, the extra items, and Delete (red, last). */
export const stepMenu = ({ canUp, canDown, onUp, onDown, onDelete, extra = [] }: StepMenuOptions): RowAction[] => [
  { id: 'move-up', label: 'Move up', icon: 'collapse', disabled: !canUp, onSelect: onUp },
  { id: 'move-down', label: 'Move down', icon: 'expand', disabled: !canDown, onSelect: onDown },
  ...extra,
  { id: 'delete', label: 'Delete', icon: 'delete', tone: 'danger', onSelect: onDelete },
];

/**
 * One step of a sequence or of a command as one row of 56 px (feature 208): handle, number, type icon,
 * title, one detail line, and the actions Edit, Duplicate, and "more".
 */
export const StepRow: React.FC<StepRowProps> = ({
  id, number, kind, icon, title, detail, selected, disabled, editDisabled, dragHandle, onEdit, onDuplicate, menu, testId,
}) => (
  <div
    className={`step-row step-row--${kind}${selected ? ' step-row--selected' : ''}`}
    data-testid={testId ?? 'step-row'}
    data-step-id={id}
  >
    <div className="step-row__handle-place">{dragHandle}</div>
    <span className="step-row__number">{number}</span>
    <span className="step-row__icon" aria-hidden="true"><Icon name={icon} size={18} /></span>
    <div className="step-row__text">
      <b className="step-row__title" title={title}>{title}</b>
      {detail ? <span className="step-row__detail" title={detail}>{detail}</span> : null}
    </div>
    <div className="step-row__actions">
      <IconButton icon="edit" label={`Edit ${title}`} disabled={disabled || editDisabled} onClick={onEdit} />
      <IconButton icon="duplicate" label={`Duplicate ${title}`} disabled={disabled} onClick={onDuplicate} />
      <RowActionMenu label={`More actions for ${title}`} actions={menu} />
    </div>
  </div>
);
