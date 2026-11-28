import React from 'react';
import { SortableContext, verticalListSortingStrategy } from '@dnd-kit/sortable';
import type { IfStepEntry, StepEntry } from '../../types/stepEntry';
import { SortableStepItem } from '../SortableStepItem';
import { DropIndicator, dropIndicatorBefore } from '../DropIndicator';
import { StepRow, stepMenu } from '../steps/StepRow';
import type { ChildBranchName, NewChildKind } from '../steps/stepFactories';
import type { StepSummary } from '../steps/sequenceStepSummary';
import { IfBlock } from './IfBlock';

export type { ChildBranchName as ChildBranch, NewChildKind };

/** What the rows and the add rows of a block need from the page. */
export type StepTreeActions = {
  numbers: Map<string, string>;
  selectedId: string | null;
  disabled?: boolean;
  summarize: (entry: StepEntry) => StepSummary;
  onEdit: (id: string) => void;
  onDuplicate: (id: string) => void;
  onMove: (id: string, delta: -1 | 1) => void;
  onDelete: (id: string) => void;
  onAddElse: (ifId: string) => void;
  onRemoveElse: (ifId: string) => void;
  onAddChild: (ownerId: string, branch: ChildBranchName, kind: NewChildKind) => void;
  isDropInvalid?: boolean;
  activeId?: string | null;
  overId?: string | null;
};

export type StepChildListProps = {
  /** The scope of the drag (the loop id, or "<if id>:then" / "<if id>:else"). */
  scopeId: string;
  steps: StepEntry[];
  actions: StepTreeActions;
  /** The data-testid of each child row wrapper. */
  stepTestId: string;
  /** True when the list sits inside a loop; an if in the list then allows break steps. */
  allowBreakSteps?: boolean;
};

/** The sortable list of the child steps of a loop or of one branch of an if. */
export const StepChildList: React.FC<StepChildListProps> = ({ scopeId, steps, actions, stepTestId, allowBreakSteps }) => {
  const ids = steps.map((s) => s.id);
  const activeInList = steps.some((s) => s.id === actions.activeId) ? actions.activeId ?? null : null;
  const overInList = steps.some((s) => s.id === actions.overId) ? actions.overId ?? null : null;
  const indicatorBefore = dropIndicatorBefore(ids, activeInList, overInList);

  return (
    <SortableContext items={ids} strategy={verticalListSortingStrategy}>
      {steps.map((step, index) => {
        const summary = actions.summarize(step);
        const menu = stepMenu({
          canUp: index > 0,
          canDown: index < steps.length - 1,
          onUp: () => actions.onMove(step.id, -1),
          onDown: () => actions.onMove(step.id, 1),
          onDelete: () => actions.onDelete(step.id),
          extra: step.type === 'If'
            ? [step.elseBody === undefined
              ? { id: 'add-else', label: 'Add else', icon: 'add' as const, onSelect: () => actions.onAddElse(step.id) }
              : { id: 'remove-else', label: 'Remove else', icon: 'remove' as const, onSelect: () => actions.onRemoveElse(step.id) }]
            : [],
        });
        return (
          <React.Fragment key={step.id}>
            {indicatorBefore === index && <DropIndicator />}
            <div className="loop-block__body-step" data-testid={stepTestId}>
              <SortableStepItem id={step.id} scopeId={scopeId} disabled={actions.disabled}>
                {(handle) => {
                  const row = (
                    <StepRow
                      id={step.id}
                      number={actions.numbers.get(step.id) ?? ''}
                      kind={summary.kind}
                      icon={summary.icon}
                      title={summary.title}
                      detail={summary.detail}
                      selected={actions.selectedId === step.id}
                      disabled={actions.disabled}
                      dragHandle={handle}
                      onEdit={() => actions.onEdit(step.id)}
                      onDuplicate={() => actions.onDuplicate(step.id)}
                      menu={menu}
                    />
                  );
                  return step.type === 'If'
                    ? <IfBlock ifEntry={step as IfStepEntry} header={row} actions={actions} allowBreakSteps={allowBreakSteps} />
                    : row;
                }}
              </SortableStepItem>
            </div>
          </React.Fragment>
        );
      })}
      {indicatorBefore === steps.length && <DropIndicator />}
    </SortableContext>
  );
};
