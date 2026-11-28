import React from 'react';
import type { IfStepEntry, StepEntry } from '../../types/stepEntry';
import { Button } from '../ui';
import { StepAddRow, StepBlock } from '../steps/StepBlock';
import { StepChildList, type StepTreeActions } from './StepChildList';

export type IfBlockProps = {
  ifEntry: IfStepEntry;
  /** The block row (a StepRow with the drag handle). */
  header: React.ReactNode;
  actions: StepTreeActions;
  /** True when the if block sits inside a loop body; enables break steps in branches. */
  allowBreakSteps?: boolean;
};

type BranchName = 'then' | 'else';

/**
 * An if as a block (feature 208): the block row, a Then list, and an Else list when it has one. Branch
 * contents follow loop-body rules (no nested loops or ifs; breaks only when the if sits inside a loop
 * body). The fields of the if and "Add else" / "Remove else" are in the side panel and the row menu.
 */
export const IfBlock: React.FC<IfBlockProps> = ({ ifEntry, header, actions, allowBreakSteps }) => {
  const { disabled } = actions;

  const renderBranch = (branch: BranchName, steps: StepEntry[]) => (
    <div className={`if-block__branch-body${actions.isDropInvalid ? ' loop-block--drop-invalid' : ''}`} data-testid={`if-${branch}-body`}>
      {steps.length === 0 && (
        <div className="step-block__empty empty-state" data-testid={`if-${branch}-empty`}>No {branch} steps yet.</div>
      )}
      <StepChildList
        scopeId={`${ifEntry.id}:${branch}`}
        steps={steps}
        actions={actions}
        stepTestId={`if-${branch}-step`}
        allowBreakSteps={allowBreakSteps}
      />
      <StepAddRow label={`Add step to ${branch}`}>
        <Button icon="add" disabled={disabled} testId={`if-${branch}-add-step`} onClick={() => actions.onAddChild(ifEntry.id, branch, 'action')}>
          Add step
        </Button>
        {allowBreakSteps && (
          <Button icon="add" disabled={disabled} testId={`if-${branch}-add-break`} onClick={() => actions.onAddChild(ifEntry.id, branch, 'break')}>
            Add break
          </Button>
        )}
      </StepAddRow>
    </div>
  );

  return (
    <StepBlock kind="if" testId="if-block" header={header}>
      <div className="if-block__branch" data-testid="if-then-branch">
        <div className="step-block__label if-block__branch-label">Then</div>
        {renderBranch('then', ifEntry.body)}
      </div>
      {ifEntry.elseBody !== undefined && (
        <div className="if-block__branch" data-testid="if-else-branch">
          <div className="step-block__label if-block__branch-label">Else</div>
          {renderBranch('else', ifEntry.elseBody)}
        </div>
      )}
    </StepBlock>
  );
};
