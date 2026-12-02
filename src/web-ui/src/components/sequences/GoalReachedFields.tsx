import React from 'react';
import type { SequencePrimitiveActionPayload } from '../../types/sequenceFlow';

/** The goal-reached step type (feature 214). */
export const GOAL_REACHED_TYPE = 'goal-reached';

/** The longest text that the service accepts. */
export const GOAL_REACHED_MAX_LENGTH = 1000;

export const isGoalReachedActionType = (type: string): boolean =>
  type.toLowerCase() === GOAL_REACHED_TYPE;

/** The payload of a new goal-reached step. The text is empty, so the author must write it. */
export const createDefaultGoalReachedAction = (): SequencePrimitiveActionPayload => ({
  type: GOAL_REACHED_TYPE,
  schemaVersion: '1',
  payload: { message: '' },
});

export type GoalReachedFieldsProps = {
  action: SequencePrimitiveActionPayload;
  onChange: (action: SequencePrimitiveActionPayload) => void;
  scope?: unknown;
  disabled?: boolean;
  idPrefix: string;
};

/**
 * Field form of the goal-reached step (feature 214). The step ends the run at once with the outcome
 * "goal reached". It has one required text. The text can have parameter and step-result placeholders.
 */
export const GoalReachedFields: React.FC<GoalReachedFieldsProps> = ({ action, onChange, disabled, idPrefix }) => {
  const payload = action.payload ?? {};
  const message = typeof payload.message === 'string' ? payload.message : '';
  const fieldId = `${idPrefix}-message`;
  const blank = message.trim() === '';

  return (
    <div className="goal-reached-fields" data-testid="goal-reached-fields">
      <p className="primitive-action-fields__type">
        Inline action: <code data-testid="primitive-action-type">{action.type}</code>
      </p>
      <div className="primitive-action-fields__field">
        <label htmlFor={fieldId} className="parameterizable-field-label">Text</label>
        <textarea
          id={fieldId}
          className="parameterizable-field-input"
          rows={3}
          maxLength={GOAL_REACHED_MAX_LENGTH}
          value={message}
          disabled={disabled}
          required
          aria-invalid={blank ? true : undefined}
          onChange={(event) => onChange({ ...action, payload: { message: event.target.value } })}
        />
        <p className="primitive-action-fields__hint" data-testid="goal-reached-hint">
          Use {'{{step.<stepId>.matchedImageId}}'} for the image that an earlier step found, and {'{{parameterName}}'} for a parameter value.
        </p>
        <p className="primitive-action-fields__hint" data-testid="goal-reached-counter">
          {message.length} / {GOAL_REACHED_MAX_LENGTH} characters
        </p>
        {blank && (
          <p className="parameterizable-field-error-text" role="alert">The text is required.</p>
        )}
      </div>
    </div>
  );
};
