import type React from 'react';
import type { IconName } from '../ui/icons';
import type { RowAction } from '../ui/types';
import type { StepKind } from './StepRow';

/** One row of a step list (feature 208). A loop or an if has `renderBlock`. */
export type StepListItem = {
  id: string;
  number: string;
  kind: StepKind;
  icon: IconName;
  title: string;
  detail?: string;
  selected?: boolean;
  editDisabled?: boolean;
  menu: RowAction[];
  onEdit: () => void;
  onDuplicate: () => void;
  /** Wraps the row (the header) and the children in a block. */
  renderBlock?: (header: React.ReactNode) => React.ReactNode;
};
