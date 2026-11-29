import React from 'react';
import type {
  CommandStepOutcomeExpectedState,
  ParameterConditionOperator,
  SequenceStepCondition
} from '../../types/sequenceFlow';
import { COMMAND_STEP_OUTCOME_STATES, PARAMETER_CONDITION_OPERATORS } from '../../types/sequenceFlow';
import { SimilarityInput } from './SimilarityInput';
import { ImageSelectorDropdown } from '../images/ImageSelectorDropdown';
import { SegmentedControl } from '../ui/SegmentedControl';
import { Toggle } from '../ui/Toggle';
import {
  ALL_CONDITION_TYPES,
  COMMAND_OUTCOME_STATES,
  COMMAND_OUTCOME_TEXT,
  COMMAND_STEP_STATE_TEXT,
  CONDITION_TYPE_TEXT,
  OPERATOR_NAME,
  OPERATOR_SIGN,
  SIMILARITY_HELP,
  type ConditionType,
} from './conditionText';
import { ConditionStepsContext, type StepOption } from './conditionSteps';

/** A declared parameter of the sequence, as the parameter condition needs it (feature 193). */
export type ConditionParameter = { name: string; type: 'text' | 'number' };

export type ConditionFieldsProps = {
  condition?: SequenceStepCondition;
  disabled?: boolean;
  onConditionChange?: (condition: SequenceStepCondition) => void;
  /** Prefix for data-testid attributes; defaults to the loop editor's historical ids. */
  testIdPrefix?: string;
  /** The declared parameters of the sequence, for the name of a parameter condition (feature 193). */
  parameters?: ConditionParameter[];
  /** The condition types in the type select. The default is all 5. */
  allowedTypes?: readonly ConditionType[];
  /** The help text under the NOT switch. No text shows when it is empty. */
  negateHelp?: string;
  /** The steps that the "Step" select lists. It has priority over ConditionStepsContext. */
  steps?: StepOption[];
};

/**
 * Feature 193: the declared parameters of the sequence that the editor shows. The sequence editor sets
 * it, so each ConditionFields in an If or a Loop header gets the list with no prop at each level.
 * The `parameters` prop has priority over this context.
 */
export const ConditionParametersContext = React.createContext<ConditionParameter[] | undefined>(undefined);

const WHOLE_NUMBER = /^\s*[+-]?\d+\s*$/;

/**
 * Feature 193: the value of a parameter condition is a number when the parameter is a number parameter
 * and the text is a whole number. In all other cases, the value is the text.
 */
export const toParameterConditionValue = (
  text: string,
  parameterName: string,
  parameters: ConditionParameter[] | undefined
): string | number => {
  const declared = parameters?.find((p) => p.name === parameterName);
  if (declared?.type === 'number' && WHOLE_NUMBER.test(text)) {
    return Number.parseInt(text.trim(), 10);
  }
  return text;
};

/**
 * Shared condition editor used by while/repeat-until loop headers, if-block headers, and the break
 * panel, guaranteeing identical condition controls (feature 067, FR-008; feature 211).
 * Each field has a label above it. The option texts are readable; the stored values do not change.
 */
export const ConditionFields: React.FC<ConditionFieldsProps> = ({
  condition, disabled, onConditionChange, testIdPrefix = 'loop-condition', parameters: parametersProp,
  allowedTypes = ALL_CONDITION_TYPES, negateHelp, steps: stepsProp,
}) => {
  const parametersFromContext = React.useContext(ConditionParametersContext);
  const parameters = parametersProp ?? parametersFromContext;
  const stepsFromContext = React.useContext(ConditionStepsContext);
  const stepOptions = stepsProp ?? stepsFromContext ?? [];
  const id = (name: string) => `${testIdPrefix}-${name}-field`;
  const type = condition?.type ?? 'imageVisible';
  const change = (next: SequenceStepCondition) => onConditionChange?.(next);

  const renderStepSelect = (stepRef: string, onPick: (value: string) => void) => (
    <div className="field">
      <label htmlFor={id('stepRef')}>Step</label>
      <select
        id={id('stepRef')}
        data-testid={`${testIdPrefix}-stepRef`}
        value={stepRef}
        disabled={disabled}
        onChange={(e) => onPick(e.target.value)}
      >
        <option value="">Select a step</option>
        {stepOptions.map((option) => (
          <option key={option.value} value={option.value}>{option.label}</option>
        ))}
        {stepRef !== '' && !stepOptions.some((option) => option.value === stepRef) && (
          <option value={stepRef}>{stepRef}</option>
        )}
      </select>
    </div>
  );

  const renderImage = (imageId: string, onPick: (value: string) => void) => (
    <div className="field">
      <ImageSelectorDropdown
        id={id('imageId')}
        label="Image"
        data-testid={`${testIdPrefix}-imageId`}
        value={imageId}
        onChange={onPick}
        disabled={disabled}
      />
    </div>
  );

  return (
    <div className="step-fields">
      <div className="field">
        <label htmlFor={id('type')}>Condition</label>
        <select
          id={id('type')}
          data-testid={`${testIdPrefix}-type`}
          value={type}
          disabled={disabled}
          onChange={(e) => {
            const next = e.target.value as ConditionType;
            if (next === 'parameter') {
              change(
                condition?.type === 'parameter'
                  ? condition
                  : { type: 'parameter', name: '', operator: 'equals', value: '' }
              );
            } else if (next === 'imageVisible') {
              change({ type: 'imageVisible', imageId: condition?.type === 'imageVisible' ? condition.imageId : '', minSimilarity: null });
            } else if (next === 'matchedImage') {
              change(
                condition?.type === 'matchedImage'
                  ? condition
                  : { type: 'matchedImage', stepRef: '', imageId: '' }
              );
            } else if (next === 'commandStepOutcome') {
              change(
                condition?.type === 'commandStepOutcome'
                  ? condition
                  : { type: 'commandStepOutcome', stepRef: '', commandStepOrder: 0, expectedState: '' }
              );
            } else {
              change({ type: 'commandOutcome', stepRef: condition?.type === 'commandOutcome' ? condition.stepRef : '', expectedState: condition?.type === 'commandOutcome' ? condition.expectedState : 'success' });
            }
          }}
        >
          {allowedTypes.map((value) => (
            <option key={value} value={value}>{CONDITION_TYPE_TEXT[value]}</option>
          ))}
        </select>
      </div>

      <div className="field">
        <Toggle
          id={id('negate')}
          testId={`${testIdPrefix}-negate`}
          label="Invert the condition (NOT)"
          checked={condition?.negate ?? false}
          disabled={disabled}
          describedBy={negateHelp ? `${id('negate')}-help` : undefined}
          onChange={(checked) => {
            if (condition) change({ ...condition, negate: checked });
          }}
        />
        {negateHelp && <p id={`${id('negate')}-help`} className="form-hint step-fields__help">{negateHelp}</p>}
      </div>

      {condition?.type === 'imageVisible' && (
        <>
          {renderImage(condition.imageId, (value) => change({ ...condition, imageId: value }))}
          <div className="field">
            <label htmlFor={id('minSimilarity')}>Minimum similarity</label>
            <SimilarityInput
              id={id('minSimilarity')}
              aria-describedby={`${id('minSimilarity')}-help`}
              data-testid={`${testIdPrefix}-minSimilarity`}
              value={condition.minSimilarity}
              disabled={disabled}
              onChange={(v) => change({ ...condition, minSimilarity: v })}
            />
            <p id={`${id('minSimilarity')}-help`} className="form-hint step-fields__help">{SIMILARITY_HELP}</p>
          </div>
        </>
      )}
      {condition?.type === 'commandOutcome' && (
        <>
          {renderStepSelect(condition.stepRef, (value) => change({ ...condition, stepRef: value }))}
          <div className="field">
            <span className="step-fields__label" aria-hidden="true">Expected result</span>
            <SegmentedControl
              ariaLabel="Expected result"
              testId={`${testIdPrefix}-expectedState`}
              disabled={disabled}
              value={condition.expectedState}
              options={COMMAND_OUTCOME_STATES.map((state) => ({ value: state, label: COMMAND_OUTCOME_TEXT[state] }))}
              onChange={(value) => change({ ...condition, expectedState: value })}
            />
          </div>
        </>
      )}
      {condition?.type === 'matchedImage' && (
        <>
          {renderStepSelect(condition.stepRef, (value) => change({ ...condition, stepRef: value }))}
          {renderImage(condition.imageId, (value) => change({ ...condition, imageId: value }))}
        </>
      )}
      {condition?.type === 'parameter' && (
        <>
          <div className="field">
            <label htmlFor={id('parameterName')}>Parameter</label>
            <select
              id={id('parameterName')}
              data-testid={`${testIdPrefix}-parameterName`}
              value={condition.name}
              disabled={disabled}
              onChange={(e) => {
                const name = e.target.value;
                change({
                  ...condition,
                  name,
                  value: toParameterConditionValue(String(condition.value), name, parameters)
                });
              }}
            >
              <option value="">Select parameter</option>
              {(parameters ?? []).map((p) => (
                <option key={p.name} value={p.name}>{p.name}</option>
              ))}
              {condition.name !== '' && !(parameters ?? []).some((p) => p.name === condition.name) && (
                <option value={condition.name}>{condition.name}</option>
              )}
            </select>
          </div>
          <div className="field">
            <span className="step-fields__label" aria-hidden="true">Operator</span>
            <SegmentedControl
              ariaLabel="Operator"
              testId={`${testIdPrefix}-operator`}
              disabled={disabled}
              value={condition.operator}
              options={PARAMETER_CONDITION_OPERATORS.map((op) => ({ value: op, label: OPERATOR_SIGN[op], ariaLabel: OPERATOR_NAME[op] }))}
              onChange={(value: ParameterConditionOperator) => change({ ...condition, operator: value })}
            />
          </div>
          <div className="field">
            <label htmlFor={id('value')}>Value</label>
            <input
              id={id('value')}
              data-testid={`${testIdPrefix}-value`}
              value={String(condition.value)}
              disabled={disabled}
              onChange={(e) => change({
                ...condition,
                value: toParameterConditionValue(e.target.value, condition.name, parameters)
              })}
            />
          </div>
        </>
      )}
      {condition?.type === 'commandStepOutcome' && (
        <>
          <div className="step-fields__two">
            {renderStepSelect(condition.stepRef, (value) => change({ ...condition, stepRef: value }))}
            <div className="field">
              <label htmlFor={id('commandStepOrder')}>Command step</label>
              <input
                id={id('commandStepOrder')}
                type="number"
                min={1}
                step={1}
                data-testid={`${testIdPrefix}-commandStepOrder`}
                value={condition.commandStepOrder > 0 ? condition.commandStepOrder : ''}
                disabled={disabled}
                onChange={(e) => {
                  const parsed = Number.parseInt(e.target.value, 10);
                  change({ ...condition, commandStepOrder: Number.isNaN(parsed) ? 0 : parsed });
                }}
              />
            </div>
          </div>
          <div className="field">
            <span className="step-fields__label" aria-hidden="true">Expected result</span>
            <SegmentedControl
              ariaLabel="Expected result"
              testId={`${testIdPrefix}-expectedState`}
              disabled={disabled}
              value={condition.expectedState}
              options={COMMAND_STEP_OUTCOME_STATES.map((state) => ({ value: state, label: COMMAND_STEP_STATE_TEXT[state] }))}
              onChange={(value: CommandStepOutcomeExpectedState) => change({ ...condition, expectedState: value })}
            />
          </div>
        </>
      )}
    </div>
  );
};
