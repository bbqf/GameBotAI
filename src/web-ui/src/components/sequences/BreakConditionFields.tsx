import React from 'react';
import type { SequenceStepCondition } from '../../types/sequenceFlow';
import { ConditionFields } from './ConditionFields';
import { SegmentedControl } from '../ui/SegmentedControl';

export type BreakConditionFieldsProps = {
  breakCondition?: SequenceStepCondition;
  onChange: (breakCondition: SequenceStepCondition | undefined) => void;
  disabled?: boolean;
};

const BREAK_CONDITION_TYPES = ['imageVisible', 'commandOutcome', 'commandStepOutcome'] as const;

/**
 * The fields of a break step: "Stop the loop" with "Always" or "When a condition is true", and the shared
 * condition fields. They show in the side panel (features 208 and 211).
 */
export const BreakConditionFields: React.FC<BreakConditionFieldsProps> = ({ breakCondition, onChange, disabled }) => {
  const isUnconditional = breakCondition == null;

  return (
    <div className="step-fields" data-testid="break-step-row">
      <div className="field">
        <span className="step-fields__label" aria-hidden="true">Stop the loop</span>
        <SegmentedControl
          ariaLabel="Stop the loop"
          testId="always-break-toggle"
          disabled={disabled}
          value={isUnconditional ? 'always' : 'condition'}
          options={[
            { value: 'always', label: 'Always' },
            { value: 'condition', label: 'When a condition is true' },
          ]}
          onChange={(mode) => {
            if (mode === 'always') {
              onChange(undefined);
            } else if (isUnconditional) {
              onChange({ type: 'imageVisible', imageId: '', minSimilarity: null });
            }
          }}
        />
      </div>
      {!isUnconditional && (
        <div data-testid="break-condition-editor">
          <ConditionFields
            condition={breakCondition}
            disabled={disabled}
            onConditionChange={onChange}
            testIdPrefix="break"
            allowedTypes={BREAK_CONDITION_TYPES}
          />
        </div>
      )}
    </div>
  );
};
