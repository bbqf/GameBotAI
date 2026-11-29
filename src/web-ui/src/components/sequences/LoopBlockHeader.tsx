import React from 'react';
import type { SequenceStepCondition } from '../../types/sequenceFlow';
import { ConditionFields } from './ConditionFields';
import { CONTINUE_AT_MAX_HELP, COUNT_HELP, NEGATE_HELP } from './conditionText';
import { Toggle } from '../ui/Toggle';

export type LoopBlockHeaderProps = {
  loopType: 'count' | 'while' | 'repeatUntil';
  count?: number;
  condition?: SequenceStepCondition;
  maxIterations?: number;
  exitOnMaxIterations?: boolean;
  disabled?: boolean;
  onCountChange?: (count: number) => void;
  onMaxIterationsChange?: (maxIterations: number | undefined) => void;
  onExitOnMaxIterationsChange?: (exitOnMaxIterations: boolean) => void;
  onConditionChange?: (condition: SequenceStepCondition) => void;
};

/** The fields of a loop: "Repeat count", or the condition fields and the section "Limit" (feature 211). */
export const LoopBlockHeader: React.FC<LoopBlockHeaderProps> = ({
  loopType, count, condition, maxIterations, exitOnMaxIterations, disabled,
  onCountChange, onMaxIterationsChange, onExitOnMaxIterationsChange, onConditionChange,
}) => (
  <div className="step-fields" data-testid="loop-block-header">
    {loopType === 'count' ? (
      <div className="field">
        <label htmlFor="loop-count-field">Repeat count</label>
        <input
          id="loop-count-field"
          type="number"
          min={0}
          data-testid="loop-count-input"
          aria-describedby="loop-count-help"
          value={count ?? 0}
          disabled={disabled}
          onChange={(e) => onCountChange?.(Math.max(0, parseInt(e.target.value, 10) || 0))}
        />
        <p id="loop-count-help" className="form-hint step-fields__help">{COUNT_HELP}</p>
      </div>
    ) : (
      <>
        <h3 className="step-fields__section">Condition</h3>
        <ConditionFields
          condition={condition}
          disabled={disabled}
          onConditionChange={onConditionChange}
          negateHelp={loopType === 'while' ? NEGATE_HELP.while : NEGATE_HELP.repeatUntil}
        />
        {/* A count loop is bounded by its count; the safety limit only applies to while/repeat-until. */}
        <h3 className="step-fields__section">Limit</h3>
        <div className="field">
          <label htmlFor="loop-max-iterations-field">Maximum repeats</label>
          <input
            id="loop-max-iterations-field"
            type="number"
            min={1}
            data-testid="loop-max-iterations"
            placeholder="No maximum"
            value={maxIterations ?? ''}
            disabled={disabled}
            onChange={(e) => {
              const val = parseInt(e.target.value, 10);
              onMaxIterationsChange?.(isNaN(val) ? undefined : Math.max(1, val));
            }}
          />
        </div>
        {/* Reaching the limit normally fails the step and stops the sequence. A best-effort guard wants
            the opposite: stop the loop and carry on. */}
        <div className="field">
          <Toggle
            id="loop-exit-on-max-field"
            testId="loop-exit-on-max"
            label="Continue at the maximum"
            checked={exitOnMaxIterations ?? false}
            disabled={disabled}
            describedBy="loop-exit-on-max-help"
            onChange={(checked) => onExitOnMaxIterationsChange?.(checked)}
          />
          <p id="loop-exit-on-max-help" className="form-hint step-fields__help">{CONTINUE_AT_MAX_HELP}</p>
        </div>
      </>
    )}
  </div>
);
