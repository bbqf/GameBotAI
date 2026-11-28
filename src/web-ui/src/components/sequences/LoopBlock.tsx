import React from 'react';
import type { LoopStepEntry } from '../../types/stepEntry';
import { Button } from '../ui';
import { StepAddRow, StepBlock } from '../steps/StepBlock';
import { StepChildList, type StepTreeActions } from './StepChildList';

export type LoopBlockProps = {
  loop: LoopStepEntry;
  /** The block row (a StepRow with the drag handle). */
  header: React.ReactNode;
  actions: StepTreeActions;
};

/**
 * A loop as a block (feature 208): the block row, the child step rows, and the add row. The fields of
 * the loop are in the side panel.
 */
export const LoopBlock: React.FC<LoopBlockProps> = ({ loop, header, actions }) => {
  const { disabled } = actions;
  return (
    <StepBlock kind="loop" testId="loop-block" header={header}>
      <div className={`loop-block__body${actions.isDropInvalid ? ' loop-block--drop-invalid' : ''}`} data-testid="loop-body">
        {loop.body.length === 0 && (
          <div className="step-block__empty empty-state" data-testid="loop-body-empty">No body steps yet.</div>
        )}
        <StepChildList scopeId={loop.id} steps={loop.body} actions={actions} stepTestId="loop-body-step" allowBreakSteps />
      </div>
      <StepAddRow label="Add step to loop">
        <Button icon="add" disabled={disabled} testId="add-body-step" onClick={() => actions.onAddChild(loop.id, 'body', 'action')}>
          Add step
        </Button>
        <Button icon="add" disabled={disabled} testId="add-break-step" onClick={() => actions.onAddChild(loop.id, 'body', 'break')}>
          Add break
        </Button>
        <Button icon="add" disabled={disabled} testId="add-if-step" onClick={() => actions.onAddChild(loop.id, 'body', 'if')}>
          Add if
        </Button>
      </StepAddRow>
    </StepBlock>
  );
};
