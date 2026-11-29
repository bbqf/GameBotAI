import React from 'react';
import type { SequenceStepCondition } from '../../types/sequenceFlow';
import { ConditionFields } from './ConditionFields';
import { NEGATE_HELP } from './conditionText';

export type IfBlockHeaderProps = {
  condition?: SequenceStepCondition;
  disabled?: boolean;
  onConditionChange?: (condition: SequenceStepCondition) => void;
};

/**
 * The fields of an if block: the section "Condition" and the shared condition fields (feature 067).
 * No limit fields: an if block runs its branch at most once. The panel title names the step type.
 */
export const IfBlockHeader: React.FC<IfBlockHeaderProps> = ({ condition, disabled, onConditionChange }) => (
  <div className="step-fields" data-testid="if-block-header">
    <h3 className="step-fields__section">Condition</h3>
    <ConditionFields
      condition={condition}
      disabled={disabled}
      onConditionChange={onConditionChange}
      testIdPrefix="if-condition"
      negateHelp={NEGATE_HELP.if}
    />
  </div>
);
