import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { CollisionDetection, DndContext, DragEndEvent, DragOverEvent, DragStartEvent, PointerSensor, useSensor, useSensors } from '@dnd-kit/core';
import { arrayMove } from '@dnd-kit/sortable';
import { listSequences, SequenceDto, createSequence, getSequence, updateSequence, deleteSequence, isSequenceConflictError } from '../services/sequences';
import { Button, ConfirmDialog, FooterBar, ListView, PageHeader, type ListColumn, type ListState } from '../components/ui';
import { useDeleteFlow } from '../components/authoring/useDeleteFlow';
import { DeleteReferences } from '../components/authoring/DeleteReferences';
import { listCommands, CommandDto } from '../services/commands';
import { ParameterDeclarationList } from '../components/parameters/ParameterDeclarationList';
import { ParameterBindingForm } from '../components/parameters/ParameterBindingForm';
import type { ParameterBinding, ParameterDeclaration } from '../components/parameters/types';
import { buildEditorScope } from '../components/parameters/types';
import { FormError } from '../components/Form';
import { FormSection } from '../components/unified/FormLayout';
import { SearchableDropdown, SearchableOption } from '../components/SearchableDropdown';
import { SortableSequenceStepList } from '../components/SortableSequenceStepList';
import { useUnsavedChangesPrompt } from '../hooks/useUnsavedChangesPrompt';
import { useResetSignal } from '../hooks/useResetSignal';
import { validatePerStepConditions, parseParameterErrors, parameterErrorSummary } from '../lib/validation';
import { isLinearStepArray, toCommandStepIds, toInterStepDelayRange, toLinearSteps } from '../lib/sequenceMapping';
import { LoopBlock } from '../components/sequences/LoopBlock';
import { IfBlock } from '../components/sequences/IfBlock';
import { LoopBlockHeader } from '../components/sequences/LoopBlockHeader';
import { IfBlockHeader } from '../components/sequences/IfBlockHeader';
import { BreakConditionFields } from '../components/sequences/BreakConditionFields';
import type { StepTreeActions } from '../components/sequences/StepChildList';
import { StepEditorPanel } from '../components/steps/StepEditorPanel';
import { stepMenu } from '../components/steps/StepRow';
import type { StepListItem } from '../components/steps/stepListTypes';
import { countChildren, duplicateStep, findStep, moveStep, numberSteps, removeStep, replaceStep, type StepBranch } from '../components/steps/stepTree';
import { createChildEntry, type ChildBranchName, type NewChildKind } from '../components/steps/stepFactories';
import { getUnresolvedCommandLabel, summarizeEntry, summarizeSequenceStep } from '../components/steps/sequenceStepSummary';
import { PrimitiveActionFields } from '../components/sequences/PrimitiveActionFields';
import { QUIZ_LEARN_TYPE, QUIZ_LOOKUP_TYPE, createDefaultQuizAction } from '../components/sequences/QuizActionFields';
import { createDefaultWaitForStillAction } from '../components/sequences/WaitForStillFields';
import { createDefaultGoalReachedAction } from '../components/sequences/GoalReachedFields';
import type { ActionStepEntry, LoopStepEntry, BreakStepEntry, IfStepEntry, StepEntry } from '../types/stepEntry';
import type { SequenceLinearStep, LoopConfigDto, IfConfigDto, SequencePrimitiveActionPayload, SequenceCommandReference, CommandStepOutcomeExpectedState, ParameterConditionOperator, ParameterStepCondition, SequenceStepCondition } from '../types/sequenceFlow';
import { COMMAND_STEP_OUTCOME_STATES, PARAMETER_CONDITION_OPERATORS } from '../types/sequenceFlow';
import { ConditionParametersContext, toParameterConditionValue } from '../components/sequences/ConditionFields';
import type { ConditionParameter } from '../components/sequences/ConditionFields';
import { ImageSelectorDropdown } from '../components/images/ImageSelectorDropdown';
import { SegmentedControl } from '../components/ui/SegmentedControl';
import { Toggle } from '../components/ui/Toggle';
import { ConditionStepsContext, stepOptionsBefore } from '../components/sequences/conditionSteps';
import {
  ALL_CONDITION_TYPES,
  COMMAND_OUTCOME_STATES,
  COMMAND_OUTCOME_TEXT,
  COMMAND_STEP_STATE_TEXT,
  CONDITION_TYPE_TEXT,
  NEGATE_HELP,
  OPERATOR_NAME,
  OPERATOR_SIGN,
  SIMILARITY_HELP,
  STEP_CONDITION_HELP,
} from '../components/sequences/conditionText';
import { StepThroughPanel } from '../components/stepthrough/StepThroughPanel';
import { RESCHEDULE_OPTIONS, type RescheduleOption, type SequenceStep } from '../components/steps/sequenceStepTypes';

const createDefaultRescheduleStep = (stepId: string): SequenceStep => ({
  id: makeId(),
  stepId,
  stepType: 'Action',
  actionType: 'reschedule-self',
  commandId: '',
  commandReference: undefined,
  waitReferenceImageId: '',
  waitConfidence: '',
  waitTimeoutMs: '1000',
  conditionType: 'none',
  conditionNegate: false,
  imageId: '',
  minSimilarity: '',
  outcomeStepRef: '',
  expectedState: 'success',
  rescheduleOption: 'OncePerRun',
  rescheduleTimerMode: 'relative',
  rescheduleTimerRelativeOffset: '00:10:00',
  rescheduleTimerTimeOfDay: '12:00'
});

// Feature 142: a new quiz-lookup or quiz-learn step. It is an inline action, so the editor shows its own field form.
const createDefaultQuizStep = (type: string, stepId: string): SequenceStep => ({
  ...createDefaultStep('', stepId),
  actionType: 'primitive',
  primitiveAction: createDefaultQuizAction(type),
});

// Feature 174: a new WaitForStill step with the default values. It is an inline action with its own field form.
const createDefaultWaitForStillStep = (stepId: string): SequenceStep => ({
  ...createDefaultStep('', stepId),
  actionType: 'primitive',
  primitiveAction: createDefaultWaitForStillAction(),
});

// Feature 214: a new goal-reached step. It is an inline action with its own field form and an empty text.
const createDefaultGoalReachedStep = (stepId: string): SequenceStep => ({
  ...createDefaultStep('', stepId),
  actionType: 'primitive',
  primitiveAction: createDefaultGoalReachedAction(),
});

/** The open side panel (feature 208): a draft copy of one step and the original it came from. */
type StepEditState = {
  id: string;
  isTop: boolean;
  branch: StepBranch;
  draft: SequenceStep | StepEntry;
  original: SequenceStep | StepEntry;
};

type StepConfirm = { kind: 'delete' | 'removeElse'; id: string; title: string; childCount: number };

const countEntries = (entries: StepEntry[]): number =>
  entries.reduce((total, entry) => total + 1 + (entry.type === 'If' ? countEntries(entry.body) + countEntries(entry.elseBody ?? []) : entry.type === 'Loop' ? countEntries(entry.body) : 0), 0);

type SequenceFormValue = {
  name: string;
  steps: SequenceStep[];
  useCustomDelayRange: boolean;
  delayMin: string;
  delayMax: string;
  /**
   * Parameters this sequence accepts (feature 078). A sequence need not declare a parameter merely
   * to pass one through to a nested command — unbound names inherit from the enclosing run scope —
   * so this is for values the sequence itself wants named and defaulted.
   */
  parameters: ParameterDeclaration[];
  /** Feature 122: when true, queues send no success message for this sequence. */
  excludeFromSuccessNotifications: boolean;
  /** Feature 189: when true, the bookings of this sequence always keep the requested time. */
  ignoreSmartScheduling: boolean;
  /** Feature 170: what a queue run does at its time limit. */
  onTimeLimit: 'fail' | 'end';
};

type SequenceRow = {
  id: string;
  name: string;
  stepCount: number;
  excludeFromSuccessNotifications: boolean;
  ignoreSmartScheduling: boolean;
};

const optionTexts = (row: SequenceRow): string[] => [
  ...(row.excludeFromSuccessNotifications ? ['No success notifications'] : []),
  ...(row.ignoreSmartScheduling ? ['Ignores smart scheduling'] : []),
];

const optionHelpTexts = (row: SequenceRow): string[] => [
  ...(row.excludeFromSuccessNotifications ? [EXCLUDE_NOTIFICATIONS_HELP] : []),
  ...(row.ignoreSmartScheduling ? [IGNORE_SMART_SCHEDULING_HELP] : []),
];

const sequenceColumns: ListColumn<SequenceRow>[] = [
  { id: 'name', header: 'Name', width: 'flex', render: (s) => s.name, text: (s) => s.name },
  {
    id: 'options',
    header: 'Options',
    width: 360,
    render: (s) => {
      const texts = optionTexts(s);
      return texts.length > 0 ? <span className="ui-muted">{texts.join(', ')}</span> : '—';
    },
    text: (s) => optionHelpTexts(s).join('\n'),
  },
  { id: 'steps', header: 'Steps', width: 96, align: 'end', render: (s) => <span className="ui-num">{s.stepCount}</span>, text: (s) => String(s.stepCount) },
];

const EXCLUDE_NOTIFICATIONS_HELP = 'The queue sends no success message for this sequence. It still sends failure, cancelled and recovered messages.';
const IGNORE_SMART_SCHEDULING_HELP = 'Use it for a time-critical sequence. The bookings of this sequence always keep the requested time.';

const ON_TIME_LIMIT_HELP = 'Choose "End the run as success" for a sequence that is meant to run until its time limit. The run log shows success and keeps the time-limit reason.';

// Phone support level: full (docs/mobile-ui-principles.md). A hit area of at least 44 x 44 CSS px,
// an input font of at least 16 px, and one column.
const ON_TIME_LIMIT_SELECT_STYLE = { width: '100%', boxSizing: 'border-box', minHeight: 44, minWidth: 44, fontSize: 16 } as const;

function OnTimeLimitField(props: { id: string; value: 'fail' | 'end'; disabled: boolean; onChange: (value: 'fail' | 'end') => void }) {
  return (
    <div className="field">
      <label htmlFor={props.id}>When the time limit is reached</label>
      <select
        id={props.id}
        value={props.value}
        style={ON_TIME_LIMIT_SELECT_STYLE}
        onChange={(event) => props.onChange(event.target.value === 'end' ? 'end' : 'fail')}
        disabled={props.disabled}
        aria-describedby={`${props.id}-hint`}
      >
        <option value="fail">Fail the run</option>
        <option value="end">End the run as success</option>
      </select>
      <div id={`${props.id}-hint`} className="form-hint">{ON_TIME_LIMIT_HELP}</div>
    </div>
  );
}

// Collision detection that uses the cursor position rather than the dragged item's
// bounding box, and only considers droppables in the same scope as the active item.
// This prevents body steps inside nested loops from being picked as collision targets
// when dragging a top-level step, which was causing the drop indicator to not appear.
const closestCenterToCursor: CollisionDetection = ({ active, droppableContainers, droppableRects, pointerCoordinates }) => {
  if (!pointerCoordinates) return [];
  const activeScope = active.data.current?.scopeId as string | undefined;
  let minDist = Infinity;
  let closestId: string | number | null = null;
  for (const container of droppableContainers) {
    if (activeScope && container.data.current?.scopeId !== activeScope) continue;
    const rect = droppableRects.get(container.id);
    if (!rect) continue;
    const dist = Math.abs(pointerCoordinates.y - (rect.top + rect.height / 2));
    if (dist < minDist) { minDist = dist; closestId = container.id; }
  }
  return closestId !== null ? [{ id: closestId }] : [];
};

const makeId = () => (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function' ? crypto.randomUUID() : Math.random().toString(36).slice(2));

const emptyForm: SequenceFormValue = {
  name: '',
  steps: [],
  useCustomDelayRange: false,
  delayMin: '',
  delayMax: '',
  parameters: [],
  excludeFromSuccessNotifications: false,
  ignoreSmartScheduling: false,
  onTimeLimit: 'fail'
};

const createDefaultStep = (commandId: string, stepId: string, commandReference?: SequenceCommandReference): SequenceStep => ({
  id: makeId(),
  stepId,
  stepType: 'Action',
  actionType: 'command',
  commandId,
  commandReference,
  waitReferenceImageId: '',
  waitConfidence: '',
  waitTimeoutMs: '1000',
  conditionType: 'none',
  conditionNegate: false,
  imageId: '',
  minSimilarity: '',
  outcomeStepRef: '',
  expectedState: 'success'
});

const createDefaultWaitStep = (stepId: string): SequenceStep => ({
  id: makeId(),
  stepId,
  stepType: 'Action',
  actionType: 'WaitForImage',
  commandId: '',
  commandReference: undefined,
  waitReferenceImageId: '',
  waitConfidence: '',
  waitTimeoutMs: '1000',
  conditionType: 'none',
  conditionNegate: false,
  imageId: '',
  minSimilarity: '',
  outcomeStepRef: '',
  expectedState: 'success'
});

const toStepEntries = (ids?: string[]): SequenceStep[] => (ids ?? []).map((cmdId, index) => createDefaultStep(cmdId, `step-${index + 1}`));

const appendUnresolvedCommandOption = (
  optionsByValue: Map<string, SearchableOption>,
  commandId: string,
  commandReference: SequenceCommandReference | undefined
) => {
  const normalizedId = commandId.trim();
  if (!normalizedId || optionsByValue.has(normalizedId)) {
    return;
  }

  optionsByValue.set(normalizedId, {
    value: normalizedId,
    label: getUnresolvedCommandLabel(commandReference, normalizedId)
  });
};

const collectLoopBodyCommandOptions = (optionsByValue: Map<string, SearchableOption>, body: StepEntry[] | undefined) => {
  if (!body) {
    return;
  }

  for (const entry of body) {
    if (entry.type === 'Action') {
      appendUnresolvedCommandOption(optionsByValue, entry.commandId, entry.commandReference);
      continue;
    }

    if (entry.type === 'Loop') {
      collectLoopBodyCommandOptions(optionsByValue, entry.body);
      continue;
    }

    if (entry.type === 'If') {
      collectLoopBodyCommandOptions(optionsByValue, entry.body);
      collectLoopBodyCommandOptions(optionsByValue, entry.elseBody);
    }
  }
};

const mergeCommandOptionsWithUnresolved = (liveOptions: SearchableOption[], steps: SequenceStep[]): SearchableOption[] => {
  const optionsByValue = new Map(liveOptions.map((option) => [option.value, option]));
  for (const step of steps) {
    if (step.stepType === 'Action' && step.actionType === 'command') {
      appendUnresolvedCommandOption(optionsByValue, step.commandId, step.commandReference);
      continue;
    }

    if (step.stepType === 'Loop' && step.loopEntry) {
      collectLoopBodyCommandOptions(optionsByValue, step.loopEntry.body);
      continue;
    }

    if (step.stepType === 'If' && step.ifEntry) {
      collectLoopBodyCommandOptions(optionsByValue, step.ifEntry.body);
      collectLoopBodyCommandOptions(optionsByValue, step.ifEntry.elseBody);
    }
  }

  return Array.from(optionsByValue.values());
};

const nextGeneratedStepId = (steps: SequenceStep[]): string => {
  const highest = steps.reduce((max, step) => {
    const match = /^step-(\d+)$/i.exec(step.stepId.trim());
    if (!match) {
      return max;
    }

    const parsed = Number(match[1]);
    return Number.isFinite(parsed) ? Math.max(max, parsed) : max;
  }, 0);

  return `step-${highest + 1}`;
};

const getPrimitiveAction = (step: SequenceLinearStep): SequencePrimitiveActionPayload | null => {
  const nestedPrimitive = (step.primitiveAction as { primitiveAction?: SequencePrimitiveActionPayload } | null | undefined)?.primitiveAction;
  if (nestedPrimitive && typeof nestedPrimitive.type === 'string') {
    return nestedPrimitive;
  }

  if (step.primitiveAction && typeof step.primitiveAction.type === 'string') {
    return step.primitiveAction;
  }

  if (step.action && typeof step.action.type === 'string') {
    return {
      type: step.action.type,
      schemaVersion: 'v1',
      payload: step.action.parameters
    };
  }

  return null;
};

/**
 * True for an action that dispatches inline rather than invoking a command.
 *
 * Everything the editor cannot render as a command step used to be coerced into one, which rewrote
 * the step to point at a command id that had never existed. Recognising these instead lets them
 * round-trip and be parametrized.
 */
const isInlineAction = (action: SequencePrimitiveActionPayload | null): boolean =>
  action != null && action.type.trim().length > 0 && action.type !== 'command';

const linearBodyToStepEntries = (body: SequenceLinearStep[]): StepEntry[] => {
  return body.map<StepEntry>((child) => {
    if (child.stepType === 'Break') {
      return {
        type: 'Break',
        id: makeId(),
        stepId: child.stepId,
        label: child.label,
        breakCondition: child.breakCondition ?? undefined
      } satisfies BreakStepEntry;
    }
    if (child.stepType === 'If') {
      return ifDtoToEntry(child);
    }
    const primitiveAction = getPrimitiveAction(child);
    const inline = isInlineAction(primitiveAction);
    const cmdId = inline
      ? ''
      : typeof primitiveAction?.payload?.commandId === 'string'
        ? primitiveAction.payload.commandId
        : typeof child.action?.parameters?.commandId === 'string'
          ? child.action.parameters.commandId
          : child.stepId;
    return withParameterConditionFields<ActionStepEntry>({
      type: 'Action',
      id: makeId(),
      stepId: child.stepId,
      label: child.label,
      commandId: cmdId,
      commandReference: inline ? undefined : child.commandReference ?? undefined,
      primitiveAction: inline ? primitiveAction! : undefined,
      conditionType: child.condition?.type === 'imageVisible' ? 'imageVisible'
        : child.condition?.type === 'commandOutcome' ? 'commandOutcome'
          : child.condition?.type === 'commandStepOutcome' ? 'commandStepOutcome'
            : child.condition?.type === 'matchedImage' ? 'matchedImage' : 'none',
      stepOutcomeOrder: child.condition?.type === 'commandStepOutcome' && child.condition.commandStepOrder > 0
        ? String(child.condition.commandStepOrder) : '',
      stepOutcomeState: child.condition?.type === 'commandStepOutcome' ? child.condition.expectedState : '',
      conditionNegate: child.condition?.negate ?? false,
      imageId: child.condition?.type === 'imageVisible' || child.condition?.type === 'matchedImage' ? child.condition.imageId : '',
      minSimilarity: child.condition?.type === 'imageVisible' && child.condition.minSimilarity != null ? String(child.condition.minSimilarity) : '',
      outcomeStepRef: child.condition?.type === 'commandOutcome' || child.condition?.type === 'commandStepOutcome'
        || child.condition?.type === 'matchedImage'
        ? child.condition.stepRef : '',
      expectedState: child.condition?.type === 'commandOutcome' ? child.condition.expectedState : 'success'
    }, child.condition);
  });
};

const ifDtoToEntry = (step: SequenceLinearStep): IfStepEntry => ({
  type: 'If',
  id: makeId(),
  stepId: step.stepId,
  label: step.label,
  condition: step.if?.condition,
  body: linearBodyToStepEntries(step.body ?? []),
  elseBody: step.elseBody == null ? undefined : linearBodyToStepEntries(step.elseBody)
});

const loopDtoToEntry = (step: SequenceLinearStep): LoopStepEntry => {
  const loop = step.loop!;
  const base: Pick<LoopStepEntry, 'type' | 'id' | 'stepId' | 'label'> = { type: 'Loop', id: makeId(), stepId: step.stepId, label: step.label };
  const body = linearBodyToStepEntries(step.body ?? []);
  const exitOnMaxIterations = loop.exitOnMaxIterations ?? undefined;
  if (loop.loopType === 'count') {
    return { ...base, loopType: 'count', count: loop.count, maxIterations: loop.maxIterations ?? undefined, exitOnMaxIterations, body };
  }
  if (loop.loopType === 'while') {
    return { ...base, loopType: 'while', condition: loop.condition, maxIterations: loop.maxIterations ?? undefined, exitOnMaxIterations, body };
  }
  // repeatUntil
  return { ...base, loopType: 'repeatUntil', condition: loop.condition, maxIterations: loop.maxIterations ?? undefined, exitOnMaxIterations, body };
};

const toStepEntriesFromLinear = (steps: SequenceLinearStep[]): SequenceStep[] =>
  // The label is attached here rather than in each branch below so no future branch can forget it.
  steps.map((step) => ({
    ...withParameterConditionFields(
      withMatchedImageFields(withCommandStepOutcomeFields(linearStepToFormStep(step), step), step),
      step.condition),
    label: step.label
  }));

/**
 * Feature 193: copies a parameter step condition into the form fields. A step form and a body step entry
 * have the same field names, so both use this method.
 */
const withParameterConditionFields = <T extends {
  conditionType: string;
  conditionNegate?: boolean;
  parameterName?: string;
  parameterOperator?: ParameterConditionOperator;
  parameterValue?: string;
}>(formStep: T, condition: SequenceStepCondition | null | undefined): T => {
  if (condition?.type !== 'parameter') {
    return formStep;
  }
  return {
    ...formStep,
    conditionType: 'parameter',
    conditionNegate: condition.negate ?? false,
    parameterName: condition.name,
    parameterOperator: condition.operator,
    parameterValue: String(condition.value)
  };
};

/**
 * Feature 193: the parameter condition of a step form or a body step entry. The value is a number when the
 * parameter is a number parameter and the text is a whole number, else the text. The service checks the rest.
 */
const buildParameterConditionPayload = (
  step: { parameterName?: string; parameterOperator?: ParameterConditionOperator; parameterValue?: string; conditionNegate?: boolean },
  parameters: ConditionParameter[] | undefined
): ParameterStepCondition => {
  const name = (step.parameterName ?? '').trim();
  return {
    type: 'parameter',
    name,
    operator: step.parameterOperator ?? 'equals',
    value: toParameterConditionValue(step.parameterValue ?? '', name, parameters),
    negate: step.conditionNegate || undefined
  };
};

/** Feature 181: copies a matchedImage step condition into the form fields, for every step kind. */
const withMatchedImageFields = (formStep: SequenceStep, step: SequenceLinearStep): SequenceStep => {
  const condition = step.condition;
  if (condition?.type !== 'matchedImage') {
    return formStep;
  }
  return {
    ...formStep,
    conditionType: 'matchedImage',
    conditionNegate: condition.negate ?? false,
    outcomeStepRef: condition.stepRef,
    imageId: condition.imageId
  };
};

/**
 * Feature 167: copies a commandStepOutcome step condition into the form fields. This runs for every step
 * kind, so each load branch does not need its own copy.
 */
const withCommandStepOutcomeFields = (formStep: SequenceStep, step: SequenceLinearStep): SequenceStep => {
  const condition = step.condition;
  if (condition?.type !== 'commandStepOutcome') {
    return formStep;
  }
  return {
    ...formStep,
    conditionType: 'commandStepOutcome',
    conditionNegate: condition.negate ?? false,
    outcomeStepRef: condition.stepRef,
    stepOutcomeOrder: condition.commandStepOrder > 0 ? String(condition.commandStepOrder) : '',
    stepOutcomeState: condition.expectedState
  };
};

const linearStepToFormStep = (step: SequenceLinearStep): SequenceStep => {
  {
    if (step.stepType === 'Loop' && step.loop) {
      // The entry and the step share one id, so the step tree and the drag scopes find the block by that id.
      const stepKey = makeId();
      const loopEntry = { ...loopDtoToEntry(step), id: stepKey };
      return {
        id: stepKey,
        stepId: step.stepId,
        stepType: 'Loop' as const,
        actionType: 'command' as const,
        commandId: '',
        commandReference: undefined,
        waitReferenceImageId: '',
        waitConfidence: '',
        waitTimeoutMs: '1000',
        conditionType: 'none' as const,
        conditionNegate: false,
        imageId: '',
        minSimilarity: '',
        outcomeStepRef: '',
        expectedState: 'success' as const,
        loopEntry
      };
    }

    if (step.stepType === 'Break') {
      return {
        id: makeId(),
        stepId: step.stepId,
        stepType: 'Break' as const,
        actionType: 'command' as const,
        commandId: '',
        waitReferenceImageId: '',
        waitConfidence: '',
        waitTimeoutMs: '1000',
        conditionType: 'none' as const,
        conditionNegate: false,
        imageId: '',
        minSimilarity: '',
        outcomeStepRef: '',
        expectedState: 'success' as const
      };
    }

    if (step.stepType === 'If') {
      const stepKey = makeId();
      const ifEntry = { ...ifDtoToEntry(step), id: stepKey };
      return {
        id: stepKey,
        stepId: step.stepId,
        stepType: 'If' as const,
        actionType: 'command' as const,
        commandId: '',
        commandReference: undefined,
        waitReferenceImageId: '',
        waitConfidence: '',
        waitTimeoutMs: '1000',
        conditionType: 'none' as const,
        conditionNegate: false,
        imageId: '',
        minSimilarity: '',
        outcomeStepRef: '',
        expectedState: 'success' as const,
        ifEntry
      };
    }

    const primitiveAction = getPrimitiveAction(step);
    if (primitiveAction?.type === 'reschedule-self') {
      const payload = primitiveAction.payload ?? {};
      const option = (typeof payload.option === 'string' ? payload.option : 'OncePerRun') as RescheduleOption;
      const relative = typeof payload.timerRelativeOffset === 'string' ? payload.timerRelativeOffset : undefined;
      const timeOfDay = typeof payload.timerTimeOfDay === 'string' ? payload.timerTimeOfDay : undefined;
      const base = createDefaultRescheduleStep(step.stepId);
      const rescheduleStep: SequenceStep = {
        ...base,
        rescheduleOption: option,
        rescheduleTimerMode: timeOfDay ? 'timeOfDay' : 'relative',
        rescheduleTimerRelativeOffset: relative ?? base.rescheduleTimerRelativeOffset,
        rescheduleTimerTimeOfDay: timeOfDay ? timeOfDay.slice(0, 5) : base.rescheduleTimerTimeOfDay,
      };
      if (step.condition?.type === 'imageVisible') {
        return {
          ...rescheduleStep,
          conditionType: 'imageVisible',
          conditionNegate: step.condition.negate ?? false,
          imageId: step.condition.imageId,
          minSimilarity: step.condition.minSimilarity == null ? '' : String(step.condition.minSimilarity),
        };
      }
      if (step.condition?.type === 'commandOutcome') {
        return {
          ...rescheduleStep,
          conditionType: 'commandOutcome',
          conditionNegate: step.condition.negate ?? false,
          outcomeStepRef: step.condition.stepRef,
          expectedState: step.condition.expectedState,
        };
      }
      return rescheduleStep;
    }
    if (primitiveAction?.type === 'WaitForImage') {
      const detectionTarget = primitiveAction.payload?.detectionTarget as Record<string, unknown> | undefined;
      const confidence = typeof detectionTarget?.confidence === 'number' ? String(detectionTarget.confidence) : '';
      const timeoutMs = typeof primitiveAction.payload?.timeoutMs === 'number' ? String(primitiveAction.payload.timeoutMs) : '1000';
      // Feature 175: the saved until and absentCaptures fill the two new fields. No value means present.
      const savedUntil = typeof primitiveAction.payload?.until === 'string' && primitiveAction.payload.until.toLowerCase() === 'absent'
        ? 'absent' as const
        : 'present' as const;
      const savedAbsentCaptures = typeof primitiveAction.payload?.absentCaptures === 'number'
        ? String(primitiveAction.payload.absentCaptures)
        : '';
      const baseStep = {
        ...createDefaultWaitStep(step.stepId),
        waitUntil: savedUntil,
        waitAbsentCaptures: savedAbsentCaptures
      };

      if (step.condition?.type === 'imageVisible') {
        return {
          ...baseStep,
          conditionType: 'imageVisible',
          conditionNegate: step.condition.negate ?? false,
          imageId: step.condition.imageId,
          minSimilarity: step.condition.minSimilarity == null ? '' : String(step.condition.minSimilarity),
          waitReferenceImageId: typeof detectionTarget?.referenceImageId === 'string' ? detectionTarget.referenceImageId : '',
          waitConfidence: confidence,
          waitTimeoutMs: timeoutMs,
        };
      }

      if (step.condition?.type === 'commandOutcome') {
        return {
          ...baseStep,
          conditionType: 'commandOutcome',
          conditionNegate: step.condition.negate ?? false,
          outcomeStepRef: step.condition.stepRef,
          expectedState: step.condition.expectedState,
          waitReferenceImageId: typeof detectionTarget?.referenceImageId === 'string' ? detectionTarget.referenceImageId : '',
          waitConfidence: confidence,
          waitTimeoutMs: timeoutMs,
        };
      }

      return {
        ...baseStep,
        waitReferenceImageId: typeof detectionTarget?.referenceImageId === 'string' ? detectionTarget.referenceImageId : '',
        waitConfidence: confidence,
        waitTimeoutMs: timeoutMs,
      };
    }

    // Any other inline action — a tap, a swipe, a key press. Rendered from its own payload rather
    // than coerced into a command step, which is what used to corrupt it on save.
    if (isInlineAction(primitiveAction)) {
      return {
        ...createDefaultStep('', step.stepId),
        actionType: 'primitive' as const,
        primitiveAction: primitiveAction!,
        ...conditionFieldsFrom(step),
      };
    }

    const commandId = typeof primitiveAction?.payload?.commandId === 'string'
      ? primitiveAction.payload.commandId
      : typeof step.action?.parameters?.commandId === 'string'
        ? step.action.parameters.commandId
        : step.stepId;

    if (step.condition?.type === 'imageVisible') {
      return {
        id: makeId(),
        stepId: step.stepId,
        stepType: 'Action' as const,
        actionType: 'command' as const,
        commandId,
        commandReference: step.commandReference ?? undefined,
        waitReferenceImageId: '',
        waitConfidence: '',
        waitTimeoutMs: '1000',
        conditionType: 'imageVisible',
        conditionNegate: step.condition.negate ?? false,
        imageId: step.condition.imageId,
        minSimilarity: step.condition.minSimilarity == null ? '' : String(step.condition.minSimilarity),
        outcomeStepRef: '',
        expectedState: 'success' as const,
        parameterBindings: step.parameterBindings ?? undefined,
      };
    }

    if (step.condition?.type === 'commandOutcome') {
      return {
        id: makeId(),
        stepId: step.stepId,
        stepType: 'Action' as const,
        actionType: 'command' as const,
        commandId,
        commandReference: step.commandReference ?? undefined,
        waitReferenceImageId: '',
        waitConfidence: '',
        waitTimeoutMs: '1000',
        conditionType: 'commandOutcome',
        conditionNegate: step.condition.negate ?? false,
        imageId: '',
        minSimilarity: '',
        outcomeStepRef: step.condition.stepRef,
        expectedState: step.condition.expectedState,
        parameterBindings: step.parameterBindings ?? undefined,
      };
    }

    return {
      ...createDefaultStep(commandId, step.stepId, step.commandReference ?? undefined),
      stepId: step.stepId,
      parameterBindings: step.parameterBindings ?? undefined
    };
  }
};

/** The condition half of a form step, shared by branches that differ only in their action fields. */
const conditionFieldsFrom = (step: SequenceLinearStep): Pick<
  SequenceStep, 'conditionType' | 'conditionNegate' | 'imageId' | 'minSimilarity' | 'outcomeStepRef' | 'expectedState'
> => {
  if (step.condition?.type === 'imageVisible') {
    return {
      conditionType: 'imageVisible',
      conditionNegate: step.condition.negate ?? false,
      imageId: step.condition.imageId,
      minSimilarity: step.condition.minSimilarity == null ? '' : String(step.condition.minSimilarity),
      outcomeStepRef: '',
      expectedState: 'success',
    };
  }
  if (step.condition?.type === 'commandOutcome') {
    return {
      conditionType: 'commandOutcome',
      conditionNegate: step.condition.negate ?? false,
      imageId: '',
      minSimilarity: '',
      outcomeStepRef: step.condition.stepRef,
      expectedState: step.condition.expectedState,
    };
  }
  return {
    conditionType: 'none',
    conditionNegate: false,
    imageId: '',
    minSimilarity: '',
    outcomeStepRef: '',
    expectedState: 'success',
  };
};

const buildCommandReferencePayload = (commandId: string, commandReference: SequenceCommandReference | undefined) => {
  if (!commandId.trim()) {
    return undefined;
  }

  const commandName = commandReference?.commandName?.trim();
  if (!commandName && commandReference?.isResolved !== false) {
    return undefined;
  }

  return {
    commandId: commandId.trim(),
    commandName: commandName || undefined,
    isResolved: commandReference?.isResolved ?? false
  };
};

const buildConditionPayload = (step: SequenceStep, parameters?: ConditionParameter[]) => {
  if (step.conditionType === 'parameter') {
    return buildParameterConditionPayload(step, parameters);
  }
  if (step.conditionType === 'imageVisible') {
    return {
      type: 'imageVisible' as const,
      imageId: step.imageId.trim(),
      minSimilarity: step.minSimilarity.trim() === '' ? null : Number(step.minSimilarity),
      negate: step.conditionNegate || undefined
    };
  }
  if (step.conditionType === 'commandOutcome') {
    return {
      type: 'commandOutcome' as const,
      stepRef: step.outcomeStepRef.trim(),
      expectedState: step.expectedState,
      negate: step.conditionNegate || undefined
    };
  }
  if (step.conditionType === 'commandStepOutcome') {
    return buildCommandStepOutcomePayload(step);
  }
  if (step.conditionType === 'matchedImage') {
    return buildMatchedImagePayload(step);
  }
  return null;
};

/** Feature 181: the matchedImage condition. The service checks that both fields are not empty. */
const buildMatchedImagePayload = (
  step: Pick<SequenceStep, 'outcomeStepRef' | 'imageId' | 'conditionNegate'>
) => ({
  type: 'matchedImage' as const,
  stepRef: step.outcomeStepRef.trim(),
  imageId: step.imageId.trim(),
  negate: step.conditionNegate || undefined
});

/** Feature 167: an empty or bad order is sent as 0, so the validation shows the order message. */
const buildCommandStepOutcomePayload = (
  step: Pick<SequenceStep, 'outcomeStepRef' | 'stepOutcomeOrder' | 'stepOutcomeState' | 'conditionNegate'>
) => {
  const order = Number.parseInt((step.stepOutcomeOrder ?? '').trim(), 10);
  return {
    type: 'commandStepOutcome' as const,
    stepRef: step.outcomeStepRef.trim(),
    commandStepOrder: Number.isNaN(order) ? 0 : order,
    expectedState: step.stepOutcomeState ?? '',
    negate: step.conditionNegate || undefined
  };
};

const buildLoopConfigPayload = (loop: LoopStepEntry): LoopConfigDto | null => {
  // Carried only when opted in, so a loop that never touched the flag keeps its payload identical.
  const exit = loop.exitOnMaxIterations ? { exitOnMaxIterations: true } : {};
  if (loop.loopType === 'count') {
    return { loopType: 'count', count: loop.count ?? 1, maxIterations: loop.maxIterations ?? null, ...exit };
  }
  if (loop.loopType === 'while' && loop.condition) {
    return { loopType: 'while', condition: loop.condition, maxIterations: loop.maxIterations ?? null, ...exit };
  }
  if (loop.loopType === 'repeatUntil' && loop.condition) {
    return { loopType: 'repeatUntil', condition: loop.condition, maxIterations: loop.maxIterations ?? null, ...exit };
  }
  return null;
};

const buildIfConfigPayload = (ifEntry: IfStepEntry): IfConfigDto | null =>
  ifEntry.condition ? { condition: ifEntry.condition } : null;

const ifEntryToPayloadStep = (ifEntry: IfStepEntry, stepId: string, parameters?: ConditionParameter[]): SequenceLinearStep => ({
  stepId: stepId.trim(),
  label: ifEntry.label,
  stepType: 'If',
  if: buildIfConfigPayload(ifEntry),
  body: ifEntry.body.map((entry) => bodyEntryToPayloadStep(entry, parameters)),
  elseBody: ifEntry.elseBody === undefined ? null : ifEntry.elseBody.map((entry) => bodyEntryToPayloadStep(entry, parameters))
});

const bodyEntryToPayloadStep = (entry: StepEntry, parameters?: ConditionParameter[]): SequenceLinearStep => {
  if (entry.type === 'Break') {
    const br = entry as BreakStepEntry;
    return {
      stepId: br.stepId.trim(),
      label: br.label,
      stepType: 'Break',
      breakCondition: br.breakCondition ?? null
    };
  }
  if (entry.type === 'If') {
    return ifEntryToPayloadStep(entry, entry.stepId, parameters);
  }
  // Action body step
  const a = entry as ActionStepEntry;
  const cond = a.conditionType === 'imageVisible'
    ? { type: 'imageVisible' as const, imageId: a.imageId.trim(), minSimilarity: a.minSimilarity.trim() === '' ? null : Number(a.minSimilarity), negate: a.conditionNegate || undefined }
    : a.conditionType === 'commandOutcome'
      ? { type: 'commandOutcome' as const, stepRef: a.outcomeStepRef.trim(), expectedState: a.expectedState, negate: a.conditionNegate || undefined }
      : a.conditionType === 'commandStepOutcome'
        ? buildCommandStepOutcomePayload({ ...a, conditionNegate: a.conditionNegate ?? false })
        : a.conditionType === 'matchedImage'
          ? buildMatchedImagePayload({ ...a, conditionNegate: a.conditionNegate ?? false })
          : a.conditionType === 'parameter'
            ? buildParameterConditionPayload(a, parameters)
            : null;

  // An inline action goes back exactly as it came in, apart from the slots edited in the form.
  if (a.primitiveAction) {
    return {
      stepId: entry.stepId.trim(),
      label: a.label,
      stepType: 'Action',
      primitiveAction: a.primitiveAction,
      condition: cond
    };
  }

  return {
    stepId: entry.stepId.trim(),
    label: a.label,
    stepType: 'Action',
    primitiveAction: { type: 'command', schemaVersion: 'v1', payload: { commandId: a.commandId } },
    commandReference: buildCommandReferencePayload(a.commandId, a.commandReference),
    condition: cond
  };
};

const toLinearPayloadSteps = (steps: SequenceStep[], parameters?: ConditionParameter[]): SequenceLinearStep[] => {
  return steps.map((step) => {
    if (step.stepType === 'Loop' && step.loopEntry) {
      return {
        stepId: step.stepId.trim(),
        label: step.label,
        stepType: 'Loop' as const,
        loop: buildLoopConfigPayload(step.loopEntry),
        body: step.loopEntry.body.map((entry) => bodyEntryToPayloadStep(entry, parameters))
      };
    }

    if (step.stepType === 'If' && step.ifEntry) {
      return { ...ifEntryToPayloadStep(step.ifEntry, step.stepId, parameters), label: step.label };
    }

    if (step.stepType === 'Break') {
      return {
        stepId: step.stepId.trim(),
        label: step.label,
        stepType: 'Break' as const,
        breakCondition: null // top-level breaks are unconditional
      };
    }

    if (step.actionType === 'primitive' && step.primitiveAction) {
      return {
        stepId: step.stepId.trim(),
        label: step.label,
        stepType: 'Action' as const,
        primitiveAction: step.primitiveAction,
        condition: buildConditionPayload(step, parameters)
      };
    }

    if (step.actionType === 'reschedule-self') {
      const option = step.rescheduleOption ?? 'OncePerRun';
      const payload: Record<string, unknown> = { option };
      if (option === 'Timer') {
        if (step.rescheduleTimerMode === 'timeOfDay') {
          const t = (step.rescheduleTimerTimeOfDay ?? '').trim();
          payload.timerTimeOfDay = t.length === 5 ? `${t}:00` : t;
        } else {
          payload.timerRelativeOffset = (step.rescheduleTimerRelativeOffset ?? '').trim();
        }
      }
      return {
        stepId: step.stepId.trim(),
        label: step.label,
        stepType: 'Action' as const,
        primitiveAction: { type: 'reschedule-self', schemaVersion: '1', payload },
        condition: buildConditionPayload(step, parameters)
      };
    }

    if (step.actionType === 'WaitForImage') {
      const detectionTarget = step.waitReferenceImageId.trim()
        ? {
          referenceImageId: step.waitReferenceImageId.trim(),
          confidence: step.waitConfidence.trim() === '' ? undefined : Number(step.waitConfidence),
        }
        : undefined;

      return {
        stepId: step.stepId.trim(),
        label: step.label,
        stepType: 'Action' as const,
        primitiveAction: {
          type: 'WaitForImage',
          schemaVersion: 'v1',
          payload: {
            timeoutMs: Number(step.waitTimeoutMs),
            ...(detectionTarget ? { detectionTarget } : {}),
            // Feature 175: both fields are left out in present mode, so an old step keeps its saved form.
            ...(step.waitUntil === 'absent'
              ? {
                until: 'absent',
                ...(step.waitAbsentCaptures?.trim() ? { absentCaptures: Number(step.waitAbsentCaptures) } : {})
              }
              : {})
          }
        },
        condition: buildConditionPayload(step, parameters)
      };
    }

    return {
      stepId: step.stepId.trim(),
      label: step.label,
      stepType: 'Action' as const,
      primitiveAction: {
        type: 'command',
        schemaVersion: 'v1',
        payload: {
          commandId: step.commandId
        }
      },
      commandReference: buildCommandReferencePayload(step.commandId, step.commandReference),
      condition: buildConditionPayload(step, parameters),
      // Feature 078: only send rows that actually bind something. A row left on "inherit" carries a
      // null value and is dropped here, so an unparametrized step stays byte-identical on the wire.
      ...buildParameterBindingsPayload(step.parameterBindings)
    };
  });
};

/**
 * Projects a step's bindings for the wire, omitting the member entirely when every row is left on
 * "inherit" (feature 078). Keeping the omission here rather than server-side means an unparametrized
 * sequence round-trips without gaining an empty array.
 */
const buildParameterBindingsPayload = (
  bindings: ParameterBinding[] | undefined,
): { parameterBindings?: ParameterBinding[] } => {
  const bound = (bindings ?? []).filter((b) => b.value !== null && b.value !== undefined);
  return bound.length > 0 ? { parameterBindings: bound } : {};
};

type SequencesPageProps = {
  initialCreate?: boolean;
  initialEditId?: string;
  navResetSignal?: number;
};

export const SequencesPage: React.FC<SequencesPageProps> = ({ initialCreate, initialEditId, navResetSignal }) => {
  const [sequences, setSequences] = useState<SequenceDto[]>([]);
  const [creating, setCreating] = useState(Boolean(initialCreate));
  const [commandOptions, setCommandOptions] = useState<SearchableOption[]>([]);
  const [commandParameters, setCommandParameters] = useState<Map<string, ParameterDeclaration[]>>(new Map());
  const [errors, setErrors] = useState<Record<string, string> | undefined>(undefined);
  const [editingId, setEditingId] = useState<string | undefined>(undefined);
  const [form, setForm] = useState<SequenceFormValue>(emptyForm);
  const [pendingStepId, setPendingStepId] = useState<string | undefined>(undefined);
  // The name of the loaded sequence. The page title uses it, so the title does not change while the name field changes.
  const [loadedName, setLoadedName] = useState<string | undefined>(undefined);
  const [submitting, setSubmitting] = useState(false);
  const [loading, setLoading] = useState(false);
  const [dirty, setDirty] = useState(false);
  // Feature 127: the step-through view. It runs the saved sequence, so it is open for a saved sequence only.
  const [stepThroughOpen, setStepThroughOpen] = useState(false);
  const [activeStepId, setActiveStepId] = useState<string | null>(null);
  const [overId, setOverId] = useState<string | null>(null);
  const [isDragInvalid, setIsDragInvalid] = useState(false);
  // Feature 208: the open step panel, the edit that waits for the "drop changes" answer, and the delete dialog.
  const [editing, setEditing] = useState<StepEditState | null>(null);
  const [pendingEditId, setPendingEditId] = useState<string | null>(null);
  const [stepConfirm, setStepConfirm] = useState<StepConfirm | null>(null);

  /**
   * What the `{ }` picker offers inside this editor: the sequence's own declarations plus the queue
   * built-ins. Derived from the live form rather than the saved sequence, so a parameter declared a
   * moment ago is immediately insertable into a step.
   */
  const editorParameterScope = useMemo(() => buildEditorScope(form.parameters), [form.parameters]);

  const sensors = useSensors(useSensor(PointerSensor, { activationConstraint: { distance: 5 } }));

  const handleDragStart = (event: DragStartEvent) => {
    setActiveStepId(event.active.id as string);
    setOverId(null);
    setIsDragInvalid(false);
  };

  const handleDragOver = (event: DragOverEvent) => {
    const activeScope = event.active.data.current?.scopeId;
    const overScope = event.over?.data.current?.scopeId;
    setIsDragInvalid(!!activeScope && !!overScope && activeScope !== overScope);
    setOverId(event.over?.id as string ?? null);
  };

  const handleDragEnd = (event: DragEndEvent) => {
    const { active, over } = event;
    setActiveStepId(null);
    setOverId(null);
    setIsDragInvalid(false);
    if (!over || active.id === over.id) return;
    const activeScope = active.data.current?.scopeId as string | undefined;
    const overScope = over.data.current?.scopeId as string | undefined;
    if (!activeScope || !overScope || activeScope !== overScope) return;

    if (activeScope === 'root') {
      setForm((prev) => {
        const oldIndex = prev.steps.findIndex((s) => s.id === active.id);
        const newIndex = prev.steps.findIndex((s) => s.id === over.id);
        if (oldIndex === -1 || newIndex === -1) return prev;
        return { ...prev, steps: arrayMove(prev.steps, oldIndex, newIndex) };
      });
      setDirty(true);
    } else {
      setForm((prev) => {
        const loopStep = prev.steps.find((s) => s.stepType === 'Loop' && s.loopEntry?.id === activeScope);
        if (loopStep?.loopEntry) {
          const body = loopStep.loopEntry.body;
          const oldIndex = body.findIndex((s) => s.id === active.id);
          const newIndex = body.findIndex((s) => s.id === over.id);
          if (oldIndex === -1 || newIndex === -1) return prev;
          const newBody = arrayMove(body, oldIndex, newIndex);
          return {
            ...prev,
            steps: prev.steps.map((s) =>
              s.id === loopStep.id ? { ...s, loopEntry: { ...s.loopEntry!, body: newBody } } : s
            ),
          };
        }

        // If-branch scopes are "<ifEntryId>:then" / "<ifEntryId>:else" (feature 067).
        const separatorIndex = activeScope.lastIndexOf(':');
        if (separatorIndex <= 0) return prev;
        const ifId = activeScope.slice(0, separatorIndex);
        const branchName = activeScope.slice(separatorIndex + 1);
        if (branchName !== 'then' && branchName !== 'else') return prev;

        const reorderBranch = (entry: IfStepEntry): IfStepEntry | null => {
          if (entry.id !== ifId) return null;
          const branch = branchName === 'then' ? entry.body : entry.elseBody;
          if (!branch) return null;
          const oldIndex = branch.findIndex((s) => s.id === active.id);
          const newIndex = branch.findIndex((s) => s.id === over.id);
          if (oldIndex === -1 || newIndex === -1) return null;
          const newBranch = arrayMove(branch, oldIndex, newIndex);
          return branchName === 'then' ? { ...entry, body: newBranch } : { ...entry, elseBody: newBranch };
        };

        for (const s of prev.steps) {
          if (s.stepType === 'If' && s.ifEntry) {
            const updated = reorderBranch(s.ifEntry);
            if (updated) {
              return { ...prev, steps: prev.steps.map((c) => (c.id === s.id ? { ...c, ifEntry: updated } : c)) };
            }
          }
          if (s.stepType === 'Loop' && s.loopEntry) {
            let changed = false;
            const newBody = s.loopEntry.body.map((b) => {
              if (b.type === 'If') {
                const updated = reorderBranch(b);
                if (updated) { changed = true; return updated; }
              }
              return b;
            });
            if (changed) {
              return { ...prev, steps: prev.steps.map((c) => (c.id === s.id ? { ...c, loopEntry: { ...c.loopEntry!, body: newBody } } : c)) };
            }
          }
        }
        return prev;
      });
      setDirty(true);
    }
  };

  const handleDragCancel = () => {
    setActiveStepId(null);
    setOverId(null);
    setIsDragInvalid(false);
  };
  const [filterName, setFilterName] = useState('');
  const [tableMessage, setTableMessage] = useState<string | undefined>(undefined);
  const [tableError, setTableError] = useState<string | undefined>(undefined);
  const [loadedVersion, setLoadedVersion] = useState(1);

  useEffect(() => {
    let mounted = true;
    setLoading(true);
    Promise.all([listSequences(), listCommands()])
      .then(([seqs, cmds]: [SequenceDto[], CommandDto[]]) => {
        if (!mounted) return;
        setSequences(seqs);
        setCommandOptions(cmds.map((c) => ({ value: c.id, label: c.name })));
        // Feature 078: each command's declarations, so a step's binding form renders without an
        // extra fetch per step.
        setCommandParameters(new Map(cmds.map((c) => [c.id, c.parameters ?? []])));
        setTableError(undefined);
      })
      .catch((err: any) => {
        if (!mounted) return;
        setSequences([]);
        setCommandOptions([]);
        setCommandParameters(new Map());
        setTableError(err?.message ?? 'Failed to load sequences');
      })
      .finally(() => {
        if (mounted) setLoading(false);
      });
    return () => {
      mounted = false;
    };
  }, []);

  const { confirmNavigate } = useUnsavedChangesPrompt(dirty);
  const editorOpen = creating || Boolean(editingId);

  // FR-002: the step-through is for a saved sequence with no unsaved edits. The button shows the reason.
  const stepThroughDisabledReason: string | undefined = !editingId
    ? 'Save the sequence first. The step-through runs the saved sequence.'
    : dirty
      ? 'Save your changes first. The step-through runs the saved sequence, not the unsaved edits.'
      : submitting || loading
        ? 'Wait until the page has loaded.'
        : undefined;

  const commandLookup = useMemo(() => new Map(commandOptions.map((o) => [o.value, o.label])), [commandOptions]);
  const editorCommandOptions = useMemo(() => mergeCommandOptionsWithUnresolved(commandOptions, form.steps), [commandOptions, form.steps]);
  const sequenceRows = useMemo(() => sequences.map((s) => ({ id: s.id, name: s.name, stepCount: s.steps?.length ?? 0, excludeFromSuccessNotifications: s.excludeFromSuccessNotifications === true, ignoreSmartScheduling: s.ignoreSmartScheduling === true })), [sequences]);

  const displayedSequences = useMemo(() => {
    const query = filterName.trim().toLowerCase();
    return sequenceRows
      .filter((s) => !query || s.name.toLowerCase().includes(query))
      .sort((a, b) => a.name.localeCompare(b.name));
  }, [sequenceRows, filterName]);

  const reloadSequences = async () => {
    setLoading(true);
    try {
      const data = await listSequences();
      setSequences(data);
      setTableError(undefined);
    } catch (err: any) {
      setSequences([]);
      setTableError(err?.message ?? 'Failed to load sequences');
    } finally {
      setLoading(false);
    }
  };

  const loadSequenceIntoForm = async (id: string) => {
    const s = await getSequence(id);
    const commandIds = toCommandStepIds(s.steps);
    const linearSteps = toLinearSteps(s.steps);
    const hasPerStep = isLinearStepArray(s.steps) && linearSteps.length > 0;
    const delayRange = toInterStepDelayRange(s.interStepDelayRangeMs);
    setStepThroughOpen(false);
    setEditing(null);
    setPendingEditId(null);
    setEditingId(id);
    setCreating(false);
    setPendingStepId(undefined);
    setForm({
      name: s.name,
      steps: hasPerStep ? toStepEntriesFromLinear(linearSteps) : toStepEntries(commandIds),
      useCustomDelayRange: delayRange !== null,
      delayMin: delayRange ? String(delayRange.min) : '',
      delayMax: delayRange ? String(delayRange.max) : '',
      parameters: s.parameters ?? [],
      excludeFromSuccessNotifications: s.excludeFromSuccessNotifications === true,
      ignoreSmartScheduling: s.ignoreSmartScheduling === true,
      onTimeLimit: s.onTimeLimit === 'end' ? 'end' : 'fail'
    });
    setLoadedVersion(s.version ?? 1);
    setLoadedName(s.name);
    setDirty(false);
  };

  const resetForm = () => {
    setStepThroughOpen(false);
    setEditing(null);
    setPendingEditId(null);
    setForm(emptyForm);
    setPendingStepId(undefined);
    setLoadedVersion(1);
    setLoadedName(undefined);
    setErrors(undefined);
    setDirty(false);
  };

  const backToList = () => {
    if (!confirmNavigate()) return;
    setStepThroughOpen(false);
    setCreating(false);
    setEditingId(undefined);
    resetForm();
  };

  useResetSignal(navResetSignal, () => { if (editorOpen) backToList(); });

  const renderActionStepFields = useCallback((
    step: SequenceStep,
    index: number,
    update: (fn: (candidate: SequenceStep) => SequenceStep) => void
  ): React.ReactNode => {
    const topStepOptions = form.steps.slice(0, index).map((candidate, candidateIndex) => ({
      value: candidate.stepId,
      label: `Step ${candidateIndex + 1} · ${summarizeSequenceStep(candidate, commandLookup).title}`,
    }));
    const renderStepRefSelect = (fieldId: string, value: string, onPick: (next: string) => void) => (
      <div className="field sequence-step-condition-field sequence-step-condition-field--step-ref">
        <label htmlFor={fieldId}>Step</label>
        <select
          id={fieldId}
          value={value}
          onChange={(event) => onPick(event.target.value)}
          disabled={submitting || loading}
        >
          <option value="">Select a step</option>
          {topStepOptions.map((option) => (
            <option key={option.value} value={option.value}>{option.label}</option>
          ))}
          {value !== '' && !topStepOptions.some((option) => option.value === value) && (
            <option value={value}>{value}</option>
          )}
        </select>
      </div>
    );
    return (
    <div className="step-fields">
      {/*
        Feature 078: the invoked command's parameters, every row defaulting to "inherit" so a value
        already in scope (a queue built-in, or a template-entry value) flows down untouched. Only
        override here when the value is a property of THIS step rather than of the instance.
      */}
      {step.stepType === 'Action' && step.actionType === 'command'
        && (commandParameters.get(step.commandId)?.length ?? 0) > 0 && (
        <div className="sequence-step-condition-field sequence-step-condition-field--parameters">
          <ParameterBindingForm
            declarations={commandParameters.get(step.commandId) ?? []}
            bindings={step.parameterBindings ?? []}
            sequenceDeclarations={form.parameters}
            disabled={submitting || loading}
            onChange={(bindings) => {
              update((candidate) => ({ ...candidate, parameterBindings: bindings }));
            }}
          />
        </div>
      )}

      {step.stepType === 'Action' && step.actionType === 'primitive' && step.primitiveAction && (
        <div className="sequence-step-condition-field sequence-step-condition-field--primitive-action">
          <PrimitiveActionFields
            idPrefix={`step-action-${step.id}`}
            action={step.primitiveAction}
            scope={editorParameterScope}
            disabled={submitting || loading}
            onChange={(action) => {
              update((candidate) => ({ ...candidate, primitiveAction: action }));
            }}
          />
        </div>
      )}

      {step.stepType === 'Action' && step.actionType === 'WaitForImage' && (
        <>
          <div className="sequence-step-condition-field sequence-step-condition-field--image-id">
            <ImageSelectorDropdown
              id={`step-wait-image-id-${step.id}`}
              label="Image"
              value={step.waitReferenceImageId}
              onChange={(id) => {
                update((candidate) => ({ ...candidate, waitReferenceImageId: id, waitConfidence: id ? candidate.waitConfidence : '' }));
              }}
              disabled={submitting || loading}
            />
          </div>

          <div className="sequence-step-condition-field sequence-step-condition-field--min-similarity">
            <label htmlFor={`step-wait-confidence-${step.id}`}>Minimum similarity</label>
            <input
              id={`step-wait-confidence-${step.id}`}
              inputMode="decimal"
              value={step.waitConfidence}
              onChange={(event) => {
                update((candidate) => ({ ...candidate, waitConfidence: event.target.value }));
              }}
              disabled={submitting || loading || !step.waitReferenceImageId.trim()}
            />
          </div>

          <div className="sequence-step-condition-field sequence-step-condition-field--expected-state">
            <label htmlFor={`step-wait-timeout-${step.id}`}>Timeout (ms)</label>
            <input
              id={`step-wait-timeout-${step.id}`}
              inputMode="numeric"
              value={step.waitTimeoutMs}
              onChange={(event) => {
                update((candidate) => ({ ...candidate, waitTimeoutMs: event.target.value }));
              }}
              disabled={submitting || loading}
            />
          </div>

          <div className="sequence-step-condition-field sequence-step-condition-field--expected-state">
            <label htmlFor={`step-wait-until-${step.id}`}>Wait until</label>
            <select
              id={`step-wait-until-${step.id}`}
              value={step.waitUntil ?? 'present'}
              onChange={(event) => {
                const value = event.target.value === 'absent' ? 'absent' : 'present';
                update((candidate) => ({ ...candidate, waitUntil: value }));
              }}
              disabled={submitting || loading}
            >
              <option value="present">The image shows</option>
              <option value="absent">The image is gone</option>
            </select>
          </div>

          {step.waitUntil === 'absent' && (
            <div className="sequence-step-condition-field sequence-step-condition-field--min-similarity">
              <label htmlFor={`step-wait-absent-captures-${step.id}`}>Absent captures</label>
              <input
                id={`step-wait-absent-captures-${step.id}`}
                type="number"
                min={1}
                step={1}
                inputMode="numeric"
                placeholder="2"
                value={step.waitAbsentCaptures ?? ''}
                onChange={(event) => {
                  update((candidate) => ({ ...candidate, waitAbsentCaptures: event.target.value }));
                }}
                disabled={submitting || loading}
              />
            </div>
          )}
        </>
      )}

      {step.stepType === 'Action' && step.actionType === 'reschedule-self' && (
        <>
          <div className="sequence-step-condition-field sequence-step-condition-field--reschedule-option">
            <label htmlFor={`step-reschedule-option-${step.id}`}>Reschedule option</label>
            <select
              id={`step-reschedule-option-${step.id}`}
              value={step.rescheduleOption ?? 'OncePerRun'}
              onChange={(event) => {
                const value = event.target.value as RescheduleOption;
                update((candidate) => ({ ...candidate, rescheduleOption: value }));
              }}
              disabled={submitting || loading}
            >
              {RESCHEDULE_OPTIONS.map((opt) => (
                <option key={opt.value} value={opt.value}>{opt.label}</option>
              ))}
            </select>
          </div>

          {(step.rescheduleOption ?? 'OncePerRun') === 'Timer' && (
            <>
              <div className="sequence-step-condition-field sequence-step-condition-field--reschedule-timer-mode">
                <label htmlFor={`step-reschedule-timer-mode-${step.id}`}>Timer mode</label>
                <select
                  id={`step-reschedule-timer-mode-${step.id}`}
                  value={step.rescheduleTimerMode ?? 'relative'}
                  onChange={(event) => {
                    const value = event.target.value as 'relative' | 'timeOfDay';
                    update((candidate) => ({ ...candidate, rescheduleTimerMode: value }));
                  }}
                  disabled={submitting || loading}
                >
                  <option value="relative">Relative offset</option>
                  <option value="timeOfDay">Time of day</option>
                </select>
              </div>

              {(step.rescheduleTimerMode ?? 'relative') === 'relative' ? (
                <div className="sequence-step-condition-field sequence-step-condition-field--reschedule-offset">
                  <label htmlFor={`step-reschedule-offset-${step.id}`}>Relative offset (HH:mm:ss)</label>
                  <input
                    id={`step-reschedule-offset-${step.id}`}
                    value={step.rescheduleTimerRelativeOffset ?? ''}
                    placeholder="00:10:00"
                    onChange={(event) => {
                      update((candidate) => ({ ...candidate, rescheduleTimerRelativeOffset: event.target.value }));
                    }}
                    disabled={submitting || loading}
                  />
                </div>
              ) : (
                <div className="sequence-step-condition-field sequence-step-condition-field--reschedule-time-of-day">
                  <label htmlFor={`step-reschedule-time-${step.id}`}>Time of day</label>
                  <input
                    id={`step-reschedule-time-${step.id}`}
                    type="time"
                    value={step.rescheduleTimerTimeOfDay ?? ''}
                    onChange={(event) => {
                      update((candidate) => ({ ...candidate, rescheduleTimerTimeOfDay: event.target.value }));
                    }}
                    disabled={submitting || loading}
                  />
                </div>
              )}
            </>
          )}
        </>
      )}

      <h3 className="step-fields__section">Condition</h3>
      <div className="field sequence-step-condition-field sequence-step-condition-field--type">
        <label htmlFor={`step-condition-type-${step.id}`}>Condition</label>
        <select
          id={`step-condition-type-${step.id}`}
          value={step.conditionType}
          onChange={(event) => {
            const value = event.target.value as SequenceStep['conditionType'];
            update((candidate) => ({
                  ...candidate,
                  conditionType: value,
                  imageId: value === 'imageVisible' || value === 'matchedImage' ? candidate.imageId : '',
                  minSimilarity: value === 'imageVisible' ? candidate.minSimilarity : '',
                  outcomeStepRef: value === 'commandOutcome' || value === 'commandStepOutcome' || value === 'matchedImage'
                    ? candidate.outcomeStepRef : '',
                  expectedState: value === 'commandOutcome' ? candidate.expectedState : 'success',
                  stepOutcomeOrder: value === 'commandStepOutcome' ? candidate.stepOutcomeOrder : '',
                  stepOutcomeState: value === 'commandStepOutcome' ? candidate.stepOutcomeState : '',
                  parameterName: value === 'parameter' ? candidate.parameterName ?? '' : undefined,
                  parameterOperator: value === 'parameter' ? candidate.parameterOperator ?? 'equals' : undefined,
                  parameterValue: value === 'parameter' ? candidate.parameterValue ?? '' : undefined
                }));
          }}
          disabled={submitting || loading}
        >
          <option value="none">None</option>
          {ALL_CONDITION_TYPES.map((type) => (
            <option key={type} value={type}>{CONDITION_TYPE_TEXT[type]}</option>
          ))}
        </select>
        <p className="form-hint step-fields__help">{STEP_CONDITION_HELP}</p>
      </div>

      {step.conditionType !== 'none' && (
        <div className="field sequence-step-condition-field sequence-step-condition-field--negate">
          <Toggle
            id={`step-condition-negate-field-${step.id}`}
            testId={`step-condition-negate-${step.id}`}
            label="Invert the condition (NOT)"
            checked={step.conditionNegate}
            describedBy={`step-condition-negate-help-${step.id}`}
            onChange={(checked) => {
              update((candidate) => ({ ...candidate, conditionNegate: checked }));
            }}
            disabled={submitting || loading}
          />
          <p id={`step-condition-negate-help-${step.id}`} className="form-hint step-fields__help">{NEGATE_HELP.step}</p>
        </div>
      )}

      {step.conditionType === 'imageVisible' && (
        <>
          <div className="field sequence-step-condition-field sequence-step-condition-field--image-id">
            <ImageSelectorDropdown
              id={`step-image-id-${step.id}`}
              label="Image"
              value={step.imageId}
              onChange={(id) => {
                update((candidate) => ({ ...candidate, imageId: id }));
              }}
              disabled={submitting || loading}
            />
          </div>

          <div className="field sequence-step-condition-field sequence-step-condition-field--min-similarity">
            <label htmlFor={`step-min-similarity-${step.id}`}>Minimum similarity</label>
            <input
              id={`step-min-similarity-${step.id}`}
              inputMode="decimal"
              placeholder="0.85"
              aria-describedby={`step-min-similarity-help-${step.id}`}
              value={step.minSimilarity}
              onChange={(event) => {
                const raw = event.target.value;
                if (raw === '') {
                  update((candidate) => ({ ...candidate, minSimilarity: '' }));
                  return;
                }
                // Allow any partial decimal that could become a valid 0-1 number
                if (/^[01]?\.\d*$|^\.\d*$/.test(raw)) {
                  const parsed = Number(raw);
                  if (isNaN(parsed) || parsed <= 1) {
                    update((candidate) => ({ ...candidate, minSimilarity: raw }));
                  }
                  return;
                }
                const num = Number(raw);
                if (!isNaN(num) && num >= 0 && num <= 1) {
                  update((candidate) => ({ ...candidate, minSimilarity: raw }));
                }
              }}
              disabled={submitting || loading}
            />
            <p id={`step-min-similarity-help-${step.id}`} className="form-hint step-fields__help">{SIMILARITY_HELP}</p>
          </div>
        </>
      )}

      {step.conditionType === 'matchedImage' && (
        <>
          {renderStepRefSelect(`step-matched-step-ref-${step.id}`, step.outcomeStepRef, (value) => {
            update((candidate) => ({ ...candidate, outcomeStepRef: value }));
          })}

          <div className="field sequence-step-condition-field sequence-step-condition-field--image-id">
            <ImageSelectorDropdown
              id={`step-matched-image-id-${step.id}`}
              label="Image"
              value={step.imageId}
              onChange={(id) => {
                update((candidate) => ({ ...candidate, imageId: id }));
              }}
              disabled={submitting || loading}
            />
          </div>
        </>
      )}

      {step.conditionType === 'parameter' && (
        <>
          <div className="field sequence-step-condition-field sequence-step-condition-field--parameter-name">
            <label htmlFor={`step-parameter-name-${step.id}`}>Parameter</label>
            <select
              id={`step-parameter-name-${step.id}`}
              value={step.parameterName ?? ''}
              onChange={(event) => {
                update((candidate) => ({ ...candidate, parameterName: event.target.value }));
              }}
              disabled={submitting || loading}
            >
              <option value="">Select parameter</option>
              {form.parameters.map((parameter) => (
                <option key={parameter.name} value={parameter.name}>{parameter.name}</option>
              ))}
              {(step.parameterName ?? '') !== '' && !form.parameters.some((parameter) => parameter.name === step.parameterName) && (
                <option value={step.parameterName}>{step.parameterName}</option>
              )}
            </select>
          </div>

          <div className="field sequence-step-condition-field sequence-step-condition-field--parameter-operator">
            <span className="step-fields__label" aria-hidden="true">Operator</span>
            <SegmentedControl
              ariaLabel="Operator"
              testId={`step-parameter-operator-${step.id}`}
              disabled={submitting || loading}
              value={step.parameterOperator ?? 'equals'}
              options={PARAMETER_CONDITION_OPERATORS.map((op) => ({ value: op, label: OPERATOR_SIGN[op], ariaLabel: OPERATOR_NAME[op] }))}
              onChange={(value: ParameterConditionOperator) => {
                update((candidate) => ({ ...candidate, parameterOperator: value }));
              }}
            />
          </div>

          <div className="field sequence-step-condition-field sequence-step-condition-field--parameter-value">
            <label htmlFor={`step-parameter-value-${step.id}`}>Value</label>
            <input
              id={`step-parameter-value-${step.id}`}
              value={step.parameterValue ?? ''}
              onChange={(event) => {
                update((candidate) => ({ ...candidate, parameterValue: event.target.value }));
              }}
              disabled={submitting || loading}
            />
          </div>
        </>
      )}

      {step.conditionType === 'commandOutcome' && (
        <>
          {renderStepRefSelect(`step-step-ref-${step.id}`, step.outcomeStepRef, (value) => {
            update((candidate) => ({ ...candidate, outcomeStepRef: value }));
          })}

          <div className="field sequence-step-condition-field sequence-step-condition-field--expected-state">
            <span className="step-fields__label" aria-hidden="true">Expected result</span>
            <SegmentedControl
              ariaLabel="Expected result"
              testId={`step-expected-state-${step.id}`}
              disabled={submitting || loading}
              value={step.expectedState}
              options={COMMAND_OUTCOME_STATES.map((state) => ({ value: state, label: COMMAND_OUTCOME_TEXT[state] }))}
              onChange={(value) => {
                update((candidate) => ({ ...candidate, expectedState: value }));
              }}
            />
          </div>
        </>
      )}

      {step.conditionType === 'commandStepOutcome' && (
        <>
          <div className="step-fields__two">
            {renderStepRefSelect(`step-outcome-step-ref-${step.id}`, step.outcomeStepRef, (value) => {
              update((candidate) => ({ ...candidate, outcomeStepRef: value }));
            })}

            <div className="field sequence-step-condition-field sequence-step-condition-field--command-step-order">
              <label htmlFor={`step-outcome-order-${step.id}`}>Command step</label>
              <input
                id={`step-outcome-order-${step.id}`}
                type="number"
                min={1}
                step={1}
                inputMode="numeric"
                value={step.stepOutcomeOrder ?? ''}
                onChange={(event) => {
                  update((candidate) => ({ ...candidate, stepOutcomeOrder: event.target.value }));
                }}
                disabled={submitting || loading}
              />
            </div>
          </div>

          <div className="field sequence-step-condition-field sequence-step-condition-field--expected-state">
            <span className="step-fields__label" aria-hidden="true">Expected result</span>
            <SegmentedControl
              ariaLabel="Expected result"
              testId={`step-outcome-state-${step.id}`}
              disabled={submitting || loading}
              value={step.stepOutcomeState ?? ''}
              options={COMMAND_STEP_OUTCOME_STATES.map((state) => ({ value: state, label: COMMAND_STEP_STATE_TEXT[state] }))}
              onChange={(value: CommandStepOutcomeExpectedState) => {
                update((candidate) => ({ ...candidate, stepOutcomeState: value }));
              }}
            />
          </div>
        </>
      )}
    </div>
    );
  }, [form.steps, form.parameters, submitting, loading, commandParameters, editorParameterScope, commandLookup]);

  const createLoopStep = (loopType: 'count' | 'while' | 'repeatUntil'): SequenceStep => {
    const id = makeId();
    const stepId = nextGeneratedStepId(form.steps);
    const loopEntry: LoopStepEntry = {
      type: 'Loop',
      id,
      stepId,
      loopType,
      count: loopType === 'count' ? 3 : undefined,
      condition: loopType !== 'count' ? { type: 'imageVisible', imageId: '', minSimilarity: null } : undefined,
      body: [],
    };
    return {
      id,
      stepId,
      stepType: 'Loop',
      actionType: 'command',
      commandId: '',
      waitReferenceImageId: '',
      waitConfidence: '',
      waitTimeoutMs: '1000',
      conditionType: 'none',
      conditionNegate: false,
      imageId: '',
      minSimilarity: '',
      outcomeStepRef: '',
      expectedState: 'success',
      loopEntry,
    };
  };

  const createIfStep = (): SequenceStep => {
    const id = makeId();
    const stepId = nextGeneratedStepId(form.steps);
    const ifEntry: IfStepEntry = {
      type: 'If',
      id,
      stepId,
      // Same default condition as a newly added while loop.
      condition: { type: 'imageVisible', imageId: '', minSimilarity: null },
      body: [],
    };
    return {
      id,
      stepId,
      stepType: 'If',
      actionType: 'command',
      commandId: '',
      waitReferenceImageId: '',
      waitConfidence: '',
      waitTimeoutMs: '1000',
      conditionType: 'none',
      conditionNegate: false,
      imageId: '',
      minSimilarity: '',
      outcomeStepRef: '',
      expectedState: 'success',
      ifEntry,
    };
  };

  // ---- Feature 208: the step rows, the side panel, and the row actions ----
  const applyTree = (fn: (steps: SequenceStep[]) => SequenceStep[]) => {
    setForm((prev) => ({ ...prev, steps: fn(prev.steps) }));
    setDirty(true);
  };

  const draftChanged = editing !== null && JSON.stringify(editing.draft) !== JSON.stringify(editing.original);

  // The panel closes when its step goes away (a delete, or a load of another sequence).
  useEffect(() => {
    if (editing && !findStep(form.steps, editing.id)) setEditing(null);
  }, [form.steps, editing]);

  const openEditNow = (id: string) => {
    const found = findStep(form.steps, id);
    if (!found) return;
    setStepThroughOpen(false);
    setEditing({
      id,
      isTop: found.isTop,
      branch: found.scope.branch,
      draft: JSON.parse(JSON.stringify(found.node)),
      original: JSON.parse(JSON.stringify(found.node)),
    });
  };

  const requestEdit = (id: string) => {
    if (editing?.id === id) return;
    if (editing && draftChanged) {
      setPendingEditId(id);
      return;
    }
    openEditNow(id);
  };

  const cancelEdit = () => setEditing(null);

  // Apply writes the draft into the form. A block keeps its current children (FR-014).
  const applyEdit = () => {
    if (!editing) return;
    const { id, isTop, draft } = editing;
    setForm((prev) => {
      const found = findStep(prev.steps, id);
      if (!found) return prev;
      let next: SequenceStep | StepEntry = draft;
      if (isTop) {
        const current = found.node as SequenceStep;
        const edited = draft as SequenceStep;
        if (current.stepType === 'Loop' && current.loopEntry && edited.loopEntry) {
          next = { ...edited, loopEntry: { ...edited.loopEntry, body: current.loopEntry.body } };
        } else if (current.stepType === 'If' && current.ifEntry && edited.ifEntry) {
          next = { ...edited, ifEntry: { ...edited.ifEntry, body: current.ifEntry.body, elseBody: current.ifEntry.elseBody } };
        }
      } else {
        const current = found.node as StepEntry;
        const edited = draft as StepEntry;
        if (current.type === 'Loop' && edited.type === 'Loop') {
          next = { ...edited, body: current.body };
        } else if (current.type === 'If' && edited.type === 'If') {
          next = { ...edited, body: current.body, elseBody: current.elseBody };
        }
      }
      return { ...prev, steps: replaceStep(prev.steps, id, next) };
    });
    setDirty(true);
    setEditing(null);
  };

  const duplicate = (id: string) => {
    setForm((prev) => {
      const result = duplicateStep(prev.steps, id, { makeId, makeTopStepId: nextGeneratedStepId });
      return result ? { ...prev, steps: result.steps } : prev;
    });
    setDirty(true);
  };

  const requestDelete = (id: string) => {
    const found = findStep(form.steps, id);
    if (!found) return;
    const title = found.isTop
      ? summarizeSequenceStep(found.node as SequenceStep, commandLookup).title
      : summarizeEntry(found.node as StepEntry, commandLookup).title;
    setStepConfirm({ kind: 'delete', id, title, childCount: countChildren(found.node) });
  };

  const updateIfEntry = (id: string, fn: (entry: IfStepEntry) => IfStepEntry) => {
    setForm((prev) => {
      const found = findStep(prev.steps, id);
      if (!found) return prev;
      if (found.isTop) {
        const top = found.node as SequenceStep;
        if (!top.ifEntry) return prev;
        return { ...prev, steps: replaceStep(prev.steps, id, { ...top, ifEntry: fn(top.ifEntry) }) };
      }
      const entry = found.node as StepEntry;
      if (entry.type !== 'If') return prev;
      return { ...prev, steps: replaceStep(prev.steps, id, fn(entry)) };
    });
    setDirty(true);
  };

  const addElse = (id: string) => updateIfEntry(id, (entry) => ({ ...entry, elseBody: [] }));

  const requestRemoveElse = (id: string) => {
    const found = findStep(form.steps, id);
    const ifEntry = found ? (found.isTop ? (found.node as SequenceStep).ifEntry : (found.node as IfStepEntry)) : undefined;
    const count = countEntries(ifEntry?.elseBody ?? []);
    if (count === 0) {
      updateIfEntry(id, (entry) => ({ ...entry, elseBody: undefined }));
      return;
    }
    setStepConfirm({ kind: 'removeElse', id, title: '', childCount: count });
  };

  const addChild = (ownerId: string, branch: ChildBranchName, kind: NewChildKind) => {
    setForm((prev) => {
      const found = findStep(prev.steps, ownerId);
      if (!found) return prev;
      const top = found.isTop ? (found.node as SequenceStep) : null;
      const entry = top ? (top.loopEntry ?? top.ifEntry) : (found.node as StepEntry);
      if (!entry || (entry.type !== 'Loop' && entry.type !== 'If')) return prev;
      const current = entry.type === 'If' && branch === 'else' ? entry.elseBody ?? [] : entry.body;
      const child = createChildEntry(kind, branch, current.length);
      const updated: LoopStepEntry | IfStepEntry = entry.type === 'If' && branch === 'else'
        ? { ...entry, elseBody: [...current, child] }
        : { ...entry, body: [...current, child] };
      let next: SequenceStep | StepEntry = updated;
      if (top) next = updated.type === 'Loop' ? { ...top, loopEntry: updated } : { ...top, ifEntry: updated };
      return { ...prev, steps: replaceStep(prev.steps, ownerId, next) };
    });
    setDirty(true);
  };

  const confirmStepAction = () => {
    if (!stepConfirm) return;
    const { kind, id } = stepConfirm;
    setStepConfirm(null);
    if (kind === 'delete') applyTree((steps) => removeStep(steps, id));
    else updateIfEntry(id, (entry) => ({ ...entry, elseBody: undefined }));
  };

  const numbers = numberSteps(form.steps);

  const treeActions: StepTreeActions = {
    numbers,
    selectedId: editing?.id ?? null,
    disabled: submitting || loading,
    summarize: (entry) => summarizeEntry(entry, commandLookup),
    onEdit: requestEdit,
    onDuplicate: duplicate,
    onMove: (id, delta) => applyTree((steps) => moveStep(steps, id, delta)),
    onDelete: requestDelete,
    onAddElse: addElse,
    onRemoveElse: requestRemoveElse,
    onAddChild: addChild,
    isDropInvalid: isDragInvalid,
    activeId: activeStepId,
    overId,
  };

  const stepItems: StepListItem[] = form.steps.map((s, idx) => {
    const summary = summarizeSequenceStep(s, commandLookup);
    const extra = s.stepType === 'If' && s.ifEntry
      ? [s.ifEntry.elseBody === undefined
        ? { id: 'add-else', label: 'Add else', icon: 'add' as const, onSelect: () => addElse(s.id) }
        : { id: 'remove-else', label: 'Remove else', icon: 'remove' as const, onSelect: () => requestRemoveElse(s.id) }]
      : [];
    const item: StepListItem = {
      id: s.id,
      number: numbers.get(s.id) ?? String(idx + 1),
      kind: summary.kind,
      icon: summary.icon,
      title: summary.title,
      detail: summary.detail,
      selected: editing?.id === s.id,
      menu: stepMenu({
        canUp: idx > 0,
        canDown: idx < form.steps.length - 1,
        onUp: () => applyTree((steps) => moveStep(steps, s.id, -1)),
        onDown: () => applyTree((steps) => moveStep(steps, s.id, 1)),
        onDelete: () => requestDelete(s.id),
        extra,
      }),
      onEdit: () => requestEdit(s.id),
      onDuplicate: () => duplicate(s.id),
    };
    if (s.stepType === 'Loop' && s.loopEntry) {
      const loop = s.loopEntry;
      item.renderBlock = (header) => <LoopBlock loop={loop} header={header} actions={treeActions} />;
    } else if (s.stepType === 'If' && s.ifEntry) {
      const ifEntry = s.ifEntry;
      item.renderBlock = (header) => <IfBlock ifEntry={ifEntry} header={header} actions={treeActions} />;
    }
    return item;
  });

  const editKind = editing
    ? (editing.isTop ? (editing.draft as SequenceStep).stepType : (editing.draft as StepEntry).type)
    : 'Action';
  const editTitle = editKind === 'Loop' ? 'Edit loop' : editKind === 'If' ? 'Edit if' : editKind === 'Break' ? 'Edit break' : 'Edit step';

  const panelStepOptions = editing
    ? stepOptionsBefore<SequenceStep>(
      form.steps,
      editing.id,
      numbers,
      (node) => ('stepType' in node
        ? summarizeSequenceStep(node, commandLookup).title
        : summarizeEntry(node, commandLookup).title)
    )
    : [];

  const renderEditFields = (): React.ReactNode => {
    if (!editing) return null;
    const disabled = submitting || loading;
    const patch = <D extends SequenceStep | StepEntry>(fn: (draft: D) => D) =>
      setEditing((prev) => (prev ? { ...prev, draft: fn(prev.draft as D) } : prev));

    if (editing.isTop) {
      const draft = editing.draft as SequenceStep;
      if (draft.stepType === 'Loop' && draft.loopEntry) {
        const loop = draft.loopEntry;
        const patchLoop = (change: Partial<LoopStepEntry>) =>
          patch<SequenceStep>((d) => ({ ...d, loopEntry: { ...d.loopEntry!, ...change } }));
        return (
          <LoopBlockHeader
            loopType={loop.loopType}
            count={loop.count}
            condition={loop.condition}
            maxIterations={loop.maxIterations}
            exitOnMaxIterations={loop.exitOnMaxIterations}
            disabled={disabled}
            onCountChange={(count) => patchLoop({ count })}
            onMaxIterationsChange={(maxIterations) => patchLoop({ maxIterations })}
            onExitOnMaxIterationsChange={(exitOnMaxIterations) => patchLoop({ exitOnMaxIterations })}
            onConditionChange={(condition) => patchLoop({ condition })}
          />
        );
      }
      if (draft.stepType === 'If' && draft.ifEntry) {
        return (
          <IfBlockHeader
            condition={draft.ifEntry.condition}
            disabled={disabled}
            onConditionChange={(condition) => patch<SequenceStep>((d) => ({ ...d, ifEntry: { ...d.ifEntry!, condition } }))}
          />
        );
      }
      if (draft.stepType === 'Break') {
        return <div className="form-hint">A break at the top level has no fields.</div>;
      }
      const index = form.steps.findIndex((candidate) => candidate.id === editing.id);
      return renderActionStepFields(draft, index, (fn) => patch<SequenceStep>(fn));
    }

    const draft = editing.draft as StepEntry;
    if (draft.type === 'Break') {
      return (
        <BreakConditionFields
          breakCondition={draft.breakCondition}
          disabled={disabled}
          onChange={(breakCondition) => patch<StepEntry>((d) => ({ ...d, breakCondition }) as StepEntry)}
        />
      );
    }
    if (draft.type === 'If') {
      return (
        <IfBlockHeader
          condition={draft.condition}
          disabled={disabled}
          onConditionChange={(condition) => patch<StepEntry>((d) => ({ ...d, condition }) as StepEntry)}
        />
      );
    }
    if (draft.type === 'Loop') {
      return (
        <LoopBlockHeader
          loopType={draft.loopType}
          count={draft.count}
          condition={draft.condition}
          maxIterations={draft.maxIterations}
          exitOnMaxIterations={draft.exitOnMaxIterations}
          disabled={disabled}
          onCountChange={(count) => patch<StepEntry>((d) => ({ ...d, count }) as StepEntry)}
          onMaxIterationsChange={(maxIterations) => patch<StepEntry>((d) => ({ ...d, maxIterations }) as StepEntry)}
          onExitOnMaxIterationsChange={(exitOnMaxIterations) => patch<StepEntry>((d) => ({ ...d, exitOnMaxIterations }) as StepEntry)}
          onConditionChange={(condition) => patch<StepEntry>((d) => ({ ...d, condition }) as StepEntry)}
        />
      );
    }
    const action = draft as ActionStepEntry;
    const prefix = editing.branch === 'body' ? 'loop' : `if-${editing.branch}`;
    if (action.primitiveAction) {
      return (
        <div className="loop-block__action-step" data-testid={`${prefix}-action-step`}>
          <PrimitiveActionFields
            idPrefix={`${prefix}-action-${action.id}`}
            action={action.primitiveAction}
            scope={editorParameterScope}
            disabled={disabled}
            onChange={(primitiveAction) => patch<StepEntry>((d) => ({ ...d, primitiveAction }) as StepEntry)}
          />
        </div>
      );
    }
    return (
      <div className="loop-block__action-step" data-testid={`${prefix}-action-step`}>
        <label htmlFor={`step-command-${action.id}`}>Command</label>
        <select
          id={`step-command-${action.id}`}
          data-testid={editing.branch === 'body' ? 'loop-body-command-select' : `if-${editing.branch}-command-select`}
          value={action.commandId}
          disabled={disabled}
          onChange={(e) => {
            const commandId = e.target.value;
            patch<StepEntry>((d) => ({ ...d, commandId, commandReference: undefined }) as StepEntry);
          }}
        >
          <option value="">Select command…</option>
          {editorCommandOptions.map((opt) => (
            <option key={opt.value} value={opt.value}>{opt.label}</option>
          ))}
        </select>
      </div>
    );
  };

  const stepDeleteText = stepConfirm?.kind === 'delete'
    ? (stepConfirm.childCount > 0
      ? `The block and its ${stepConfirm.childCount} ${stepConfirm.childCount === 1 ? 'step' : 'steps'} go away from this form. Save to keep the change.`
      : 'The step goes away from this form. Save to keep the change.')
    : 'Save to keep the change.';

  const stepDialogs = (
    <>
      <ConfirmDialog
        open={stepConfirm !== null}
        title={stepConfirm?.kind === 'delete'
          ? `Delete ${stepConfirm.title}?`
          : `Remove the else branch and its ${stepConfirm?.childCount ?? 0} ${stepConfirm?.childCount === 1 ? 'step' : 'steps'}?`}
        message={stepDeleteText}
        confirmText={stepConfirm?.kind === 'delete' ? 'Delete' : 'Remove else'}
        danger
        onConfirm={confirmStepAction}
        onCancel={() => setStepConfirm(null)}
      />
      <ConfirmDialog
        open={pendingEditId !== null}
        title="Drop the changes to this step?"
        message="The changes in the panel are not applied."
        confirmText="Drop changes"
        danger
        onConfirm={() => {
          const id = pendingEditId;
          setPendingEditId(null);
          if (id) openEditNow(id);
        }}
        onCancel={() => setPendingEditId(null)}
      />
    </>
  );

  const validate = (v: SequenceFormValue): Record<string, string> | undefined => {
    const next: Record<string, string> = {};
    if (!v.name.trim()) next.name = 'Name is required';

    for (const step of v.steps) {
      if (step.stepType !== 'Action') {
        continue;
      }

      if (step.actionType === 'command' && !step.commandId.trim()) {
        next.steps = 'Command steps require a command selection';
        break;
      }

      if (step.actionType === 'WaitForImage') {
        const timeout = step.waitTimeoutMs.trim();
        if (!timeout) {
          next.steps = 'Wait for image steps require a timeout in milliseconds';
          break;
        }

        const parsedTimeout = Number(timeout);
        if (!Number.isInteger(parsedTimeout) || parsedTimeout < 0) {
          next.steps = 'Wait for image timeout must be a non-negative integer';
          break;
        }

        // Feature 175: absentCaptures is a whole number of 1 or more. An empty field means the default.
        const absentCaptures = (step.waitAbsentCaptures ?? '').trim();
        if (step.waitUntil === 'absent' && absentCaptures !== '') {
          const parsedCaptures = Number(absentCaptures);
          if (!Number.isInteger(parsedCaptures) || parsedCaptures < 1) {
            next.steps = 'Absent captures must be a whole number of 1 or more';
            break;
          }
        }
      }

      if (step.actionType === 'reschedule-self' && (step.rescheduleOption ?? 'OncePerRun') === 'Timer') {
        if ((step.rescheduleTimerMode ?? 'relative') === 'timeOfDay') {
          if (!(step.rescheduleTimerTimeOfDay ?? '').trim()) {
            next.steps = 'Timer reschedule requires a time of day';
            break;
          }
        } else if (!/^\d{1,2}:\d{2}:\d{2}$/.test((step.rescheduleTimerRelativeOffset ?? '').trim())) {
          next.steps = 'Timer reschedule requires a relative offset as HH:mm:ss';
          break;
        }
      }
    }

    if (v.useCustomDelayRange) {
      if (!v.delayMin.trim()) {
        next.delayMin = 'Minimum delay is required when custom range is enabled';
      }
      if (!v.delayMax.trim()) {
        next.delayMax = 'Maximum delay is required when custom range is enabled';
      }

      const isInteger = (value: string) => /^-?\d+$/.test(value.trim());
      if (v.delayMin.trim() && !isInteger(v.delayMin)) {
        next.delayMin = 'Minimum delay must be an integer (milliseconds)';
      }
      if (v.delayMax.trim() && !isInteger(v.delayMax)) {
        next.delayMax = 'Maximum delay must be an integer (milliseconds)';
      }

      if (!next.delayMin && !next.delayMax) {
        const min = Number(v.delayMin);
        const max = Number(v.delayMax);
        if (min < 0) {
          next.delayMin = 'Minimum delay must be greater than or equal to 0';
        }
        if (max < 0) {
          next.delayMax = 'Maximum delay must be greater than or equal to 0';
        }
        if (min > max) {
          next.delayMin = 'Minimum delay must be less than or equal to maximum delay';
          next.delayMax = 'Maximum delay must be greater than or equal to minimum delay';
        }
      }
    }

    return Object.keys(next).length ? next : undefined;
  };

  useEffect(() => {
    if (!initialEditId) return;
    const load = async () => {
      try {
        setErrors(undefined);
        await loadSequenceIntoForm(initialEditId);
      } catch (err: any) {
        setErrors({ form: err?.message ?? 'Failed to load sequence' });
      }
    };
    void load();
  }, [initialEditId]);

  const addStep = (make: (steps: SequenceStep[]) => SequenceStep) => {
    setForm((prev) => ({ ...prev, steps: [...prev.steps, make(prev.steps)] }));
    setDirty(true);
  };

  const del = useDeleteFlow({
    kind: 'sequence',
    remove: deleteSequence,
    onDeleted: (target) => {
      if (editingId === target.id) {
        setEditingId(undefined);
        resetForm();
        setDirty(false);
      }
      setTableMessage('Sequence deleted.');
      void reloadSequences();
    },
    onError: (message) => {
      if (editorOpen) setErrors({ form: message });
      else setTableError(message);
    },
  });

  const startCreate = () => {
    if (!confirmNavigate()) return;
    setCreating(true);
    setEditingId(undefined);
    resetForm();
  };

  const openEdit = async (id: string) => {
    if (!confirmNavigate()) return;
    try {
      await loadSequenceIntoForm(id);
    } catch (err: any) {
      setErrors({ form: err?.message ?? 'Failed to load sequence' });
    }
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    const mode = creating ? 'create' : 'edit';
    if (mode === 'edit' && !editingId) return;
    const validation = validate(form);
    if (validation) {
      setErrors(validation);
      return;
    }

    const linearPayload = {
      name: form.name.trim(),
      version: mode === 'create' ? 1 : loadedVersion,
      steps: toLinearPayloadSteps(form.steps, form.parameters),
      interStepDelayRangeMs: form.useCustomDelayRange
        ? { min: Number(form.delayMin), max: Number(form.delayMax) }
        : null
    };

    const linearErrors = validatePerStepConditions(linearPayload.steps, form.parameters);
    if (linearErrors.length > 0) {
      setErrors({ form: linearErrors[0] });
      return;
    }

    setSubmitting(true);
    try {
      if (mode === 'create') {
        await createSequence({
          name: linearPayload.name,
          version: linearPayload.version,
          steps: linearPayload.steps,
          interStepDelayRangeMs: linearPayload.interStepDelayRangeMs,
          ...(form.parameters.length > 0 ? { parameters: form.parameters } : {}),
          // Feature 122: sent only when on. An absent member means false on create.
          ...(form.excludeFromSuccessNotifications ? { excludeFromSuccessNotifications: true } : {}),
          // Feature 189: sent only when on. An absent member means false on create.
          ...(form.ignoreSmartScheduling ? { ignoreSmartScheduling: true } : {}),
          // Feature 170: sent only for 'end'. An absent member means 'fail' on create.
          ...(form.onTimeLimit === 'end' ? { onTimeLimit: 'end' as const } : {})
        });
        setCreating(false);
        resetForm();
        setTableMessage('Sequence created.');
        await reloadSequences();
      } else if (editingId) {
        await updateSequence(editingId, {
          name: linearPayload.name,
          version: linearPayload.version,
          steps: linearPayload.steps,
          interStepDelayRangeMs: linearPayload.interStepDelayRangeMs,
          // Always sent on update (even when empty) so clearing the last declaration
          // actually persists. An absent member means "leave unchanged" server-side.
          parameters: form.parameters,
          // Feature 122: always sent on update, so a save of another change keeps the value.
          excludeFromSuccessNotifications: form.excludeFromSuccessNotifications,
          // Feature 189: always sent on update, so a save from the web UI can set it to false.
          ignoreSmartScheduling: form.ignoreSmartScheduling,
          // Feature 170: always sent on update, because PUT resets an absent value to 'fail'.
          onTimeLimit: form.onTimeLimit
        });
        await reloadSequences();
        setEditingId(undefined);
        resetForm();
        setTableMessage('Sequence updated.');
      }
    } catch (err: any) {
      if (mode === 'edit' && editingId && isSequenceConflictError(err)) {
        setErrors({ form: `Sequence has changed on the server (version ${err.payload.currentVersion}). Reloaded latest version.` });
        await loadSequenceIntoForm(editingId);
      } else {
        // Feature 078 (FR-029): surface the offending field/parameter, not a generic message.
        setErrors({ form: parameterErrorSummary(parseParameterErrors(err)) ?? err?.message ?? `Failed to ${mode === 'create' ? 'create' : 'update'} sequence` });
      }
    } finally {
      setSubmitting(false);
    }
  };

  const listState: ListState = loading && sequences.length === 0
    ? { kind: 'loading' }
    : tableError && sequences.length === 0
      ? { kind: 'error', text: tableError, onRetry: () => void reloadSequences() }
      : displayedSequences.length === 0
        ? { kind: 'empty', text: 'No sequences.' }
        : 'ready';

  const dialog = (
    <ConfirmDialog
      open={Boolean(del.target)}
      title={`Delete sequence ${del.target?.name ?? ''}?`}
      message="You cannot undo this."
      details={del.conflict && <DeleteReferences conflict={del.conflict} />}
      confirmText="Delete"
      danger
      busy={del.busy}
      confirmDisabled={Boolean(del.conflict)}
      onConfirm={() => void del.confirm()}
      onCancel={del.cancel}
    />
  );

  if (!editorOpen) {
    return (
      <section>
        <PageHeader title="Sequences" actions={<Button variant="primary" icon="add" onClick={startCreate}>Create sequence</Button>} />
        <div className="ui-message-area">
          {tableMessage && <div className="form-hint" role="status">{tableMessage}</div>}
          {tableError && sequences.length > 0 && <div className="form-error" role="alert">{tableError}</div>}
          {errors?.form && <div className="form-error" role="alert">{errors.form}</div>}
        </div>
        <div className="ui-filter-bar">
          <input
            aria-label="Filter by name"
            value={filterName}
            onChange={(e) => setFilterName(e.target.value)}
            placeholder="Filter by name"
            disabled={loading}
          />
        </div>
        <ListView<SequenceRow>
          mode="desktop"
          ariaLabel="Sequences table"
          tableClassName="sequences-list"
          columns={sequenceColumns}
          rows={displayedSequences}
          getRowKey={(s) => s.id}
          rowTestId={(s) => `sequence-row-${s.id}`}
          onRowClick={(s) => void openEdit(s.id)}
          menuLabel={(s) => `More actions for ${s.name}`}
          rowActions={(s) => ({
            visible: [{ id: 'edit', label: 'Edit', ariaLabel: `Edit ${s.name}`, icon: 'edit', onSelect: () => void openEdit(s.id) }],
            menu: [{ id: 'delete', label: 'Delete', ariaLabel: `Delete ${s.name}`, icon: 'delete', tone: 'danger', onSelect: () => del.open({ id: s.id, name: s.name }) }],
          })}
          state={listState}
        />
        {dialog}
      </section>
    );
  }

  return (
    <section>
      <PageHeader
        onBack={backToList}
        title={creating ? 'New sequence' : (loadedName ?? 'Loading…')}
        actions={(
          <Button
            icon="play"
            testId="step-through-button"
            onClick={() => { setEditing(null); setPendingEditId(null); setStepThroughOpen(true); }}
            disabled={Boolean(stepThroughDisabledReason) || stepThroughOpen}
            ariaDescribedBy={stepThroughDisabledReason ? 'step-through-reason' : undefined}
          >
            Step through
          </Button>
        )}
      />
      <div className="ui-message-area">
        {stepThroughDisabledReason && <span id="step-through-reason" className="form-hint">{stepThroughDisabledReason}</span>}
        {draftChanged && <span className="form-hint" role="status">The open step has changes that are not applied.</span>}
      </div>
      <div className={`ui-form ui-form--wide${editing ? ' ui-form--with-panel' : ''}`}>
        <form className="edit-form" onSubmit={(e) => void handleSubmit(e)}>
        <FormSection title="Basics" description="Primary details for the sequence." id="sequence-basics">
          <div className="field">
            <label htmlFor="sequence-name">Name *</label>
            <input
              id="sequence-name"
              value={form.name}
              onChange={(e) => { setErrors(undefined); setForm({ ...form, name: e.target.value }); setDirty(true); }}
              aria-invalid={Boolean(errors?.name)}
              aria-describedby={errors?.name ? 'sequence-name-error' : undefined}
              disabled={submitting || loading}
            />
            {errors?.name && <div id="sequence-name-error" className="field-error" role="alert">{errors.name}</div>}
          </div>
          <div className="field">
            <label>
              <input
                type="checkbox"
                checked={form.excludeFromSuccessNotifications}
                onChange={(event) => {
                  const enabled = event.target.checked;
                  setForm((prev) => ({ ...prev, excludeFromSuccessNotifications: enabled }));
                  setErrors(undefined);
                  setDirty(true);
                }}
                disabled={submitting || loading}
              />
              Exclude from success notifications
            </label>
            <div className="form-hint">{EXCLUDE_NOTIFICATIONS_HELP}</div>
          </div>
          <div className="field">
            <label>
              <input
                type="checkbox"
                checked={form.ignoreSmartScheduling}
                onChange={(event) => {
                  const enabled = event.target.checked;
                  setForm((prev) => ({ ...prev, ignoreSmartScheduling: enabled }));
                  setErrors(undefined);
                  setDirty(true);
                }}
                disabled={submitting || loading}
              />
              Ignore smart scheduling
            </label>
            <div className="form-hint">{IGNORE_SMART_SCHEDULING_HELP}</div>
          </div>
          <OnTimeLimitField
            id="sequence-on-time-limit"
            value={form.onTimeLimit}
            disabled={submitting || loading}
            onChange={(value) => {
              setForm((prev) => ({ ...prev, onTimeLimit: value }));
              setErrors(undefined);
              setDirty(true);
            }}
          />
          <div className="field">
            <label>
              <input
                type="checkbox"
                checked={form.useCustomDelayRange}
                onChange={(event) => {
                  const enabled = event.target.checked;
                  setForm((prev) => ({
                    ...prev,
                    useCustomDelayRange: enabled,
                    delayMin: enabled ? prev.delayMin : '',
                    delayMax: enabled ? prev.delayMax : ''
                  }));
                  setErrors(undefined);
                  setDirty(true);
                }}
                disabled={submitting || loading}
              />
              Use custom inter-step delay range
            </label>
            <div className="form-hint">Default runtime range is 100-300 ms when custom range is disabled.</div>
          </div>
          {form.useCustomDelayRange && (
            <>
              <div className="field">
                <label htmlFor="sequence-delay-min">Minimum Delay (ms) *</label>
                <input
                  id="sequence-delay-min"
                  inputMode="numeric"
                  value={form.delayMin}
                  onChange={(event) => {
                    setErrors(undefined);
                    setForm((prev) => ({ ...prev, delayMin: event.target.value }));
                    setDirty(true);
                  }}
                  aria-invalid={Boolean(errors?.delayMin)}
                  aria-describedby={errors?.delayMin ? 'sequence-delay-min-error' : undefined}
                  disabled={submitting || loading}
                />
                {errors?.delayMin && <div id="sequence-delay-min-error" className="field-error" role="alert">{errors.delayMin}</div>}
              </div>
              <div className="field">
                <label htmlFor="sequence-delay-max">Maximum Delay (ms) *</label>
                <input
                  id="sequence-delay-max"
                  inputMode="numeric"
                  value={form.delayMax}
                  onChange={(event) => {
                    setErrors(undefined);
                    setForm((prev) => ({ ...prev, delayMax: event.target.value }));
                    setDirty(true);
                  }}
                  aria-invalid={Boolean(errors?.delayMax)}
                  aria-describedby={errors?.delayMax ? 'sequence-delay-max-error' : undefined}
                  disabled={submitting || loading}
                />
                {errors?.delayMax && <div id="sequence-delay-max-error" className="field-error" role="alert">{errors.delayMax}</div>}
              </div>
            </>
          )}
        </FormSection>

        <FormSection
          title="Parameters"
          description="Values a caller supplies. A value only needs declaring here if this sequence itself names it — one passed straight through to a command is inherited automatically."
          id="sequence-parameters"
        >
          <ParameterDeclarationList
            parameters={form.parameters}
            disabled={submitting || loading}
            ownerLabel="This sequence"
            onChange={(parameters) => { setForm((prev) => ({ ...prev, parameters })); setDirty(true); }}
          />
        </FormSection>

        <FormSection title="Steps" description="Add commands in the order they should run. Select Edit on a step to set its conditions." id="sequence-steps">
          <ConditionParametersContext.Provider value={form.parameters}>
          <DndContext
            sensors={sensors}
            collisionDetection={closestCenterToCursor}
            onDragStart={handleDragStart}
            onDragOver={handleDragOver}
            onDragEnd={handleDragEnd}
            onDragCancel={handleDragCancel}
          >
            <SortableSequenceStepList
              items={stepItems}
              activeId={activeStepId}
              overId={overId}
              disabled={submitting || loading}
              emptyMessage="No steps added yet."
            />
          </DndContext>
          </ConditionParametersContext.Provider>

          <div className="sequence-add-grid">
            <div className="sequence-add-col">
              <div className="sequence-add-col__label">Command</div>
              <SearchableDropdown
                id="sequence-step-dropdown"
                label="Add command"
                options={commandOptions}
                value={pendingStepId}
                onChange={(val) => { setPendingStepId(val); setErrors(undefined); }}
                disabled={submitting || loading}
                placeholder="Select a command"
              />
              <Button
                disabled={submitting || loading || !pendingStepId}
                onClick={() => {
                  if (!pendingStepId) return;
                  const next = [...form.steps, createDefaultStep(pendingStepId, nextGeneratedStepId(form.steps))];
                  setForm({ ...form, steps: next });
                  setPendingStepId(undefined);
                  setDirty(true);
                }}
              >
                Add to steps
              </Button>
            </div>
            <div className="sequence-add-col">
              <div className="sequence-add-col__label">Loops and Conditions</div>
              <div className="sequence-add-col__buttons" data-testid="add-loop-buttons">
                <Button disabled={submitting || loading} onClick={() => addStep(() => createLoopStep('count'))}>Count</Button>
                <Button disabled={submitting || loading} onClick={() => addStep(() => createLoopStep('while'))}>While</Button>
                <Button disabled={submitting || loading} onClick={() => addStep(() => createLoopStep('repeatUntil'))}>Repeat‑Until</Button>
                <Button disabled={submitting || loading} onClick={() => addStep(() => createIfStep())}>If</Button>
              </div>
            </div>
            <div className="sequence-add-col">
              <div className="sequence-add-col__label">Special steps</div>
              <div className="sequence-add-col__buttons">
                <Button disabled={submitting || loading} onClick={() => addStep((steps) => createDefaultWaitStep(nextGeneratedStepId(steps)))}>Add wait step</Button>
                <Button testId="add-reschedule-button" disabled={submitting || loading} onClick={() => addStep((steps) => createDefaultRescheduleStep(nextGeneratedStepId(steps)))}>Add reschedule step</Button>
                <Button testId="add-quiz-lookup-button" disabled={submitting || loading} onClick={() => addStep((steps) => createDefaultQuizStep(QUIZ_LOOKUP_TYPE, nextGeneratedStepId(steps)))}>Add quiz lookup step</Button>
                <Button testId="add-quiz-learn-button" disabled={submitting || loading} onClick={() => addStep((steps) => createDefaultQuizStep(QUIZ_LEARN_TYPE, nextGeneratedStepId(steps)))}>Add quiz learn step</Button>
                <Button testId="add-wait-for-still-button" disabled={submitting || loading} onClick={() => addStep((steps) => createDefaultWaitForStillStep(nextGeneratedStepId(steps)))}>Add wait for still step</Button>
                <Button testId="add-goal-reached-button" disabled={submitting || loading} onClick={() => addStep((steps) => createDefaultGoalReachedStep(nextGeneratedStepId(steps)))}>Goal reached</Button>
              </div>
            </div>
          </div>
          <div className="form-hint">Steps execute in listed order; drag to reorder within the same level.</div>
        </FormSection>

          <FormError message={errors?.form} />

          <FooterBar
            left={(
              <>
                {!creating && editingId && (
                  <Button variant="danger-outline" onClick={() => del.open({ id: editingId, name: loadedName ?? form.name })} disabled={submitting}>Delete</Button>
                )}
                {loading && <span className="form-hint">Loading…</span>}
              </>
            )}
            right={(
              <>
                <Button variant="secondary" onClick={backToList} disabled={submitting}>Cancel</Button>
                <Button variant="primary" type="submit" disabled={submitting}>Save</Button>
              </>
            )}
          />
        </form>
        {stepThroughOpen && editingId && (
          <StepThroughPanel
            sequenceId={editingId}
            sequenceName={form.name}
            onClose={() => setStepThroughOpen(false)}
          />
        )}
      </div>
      <StepEditorPanel
        open={editing !== null}
        title={editTitle}
        draftChanged={draftChanged}
        disabled={submitting || loading}
        onApply={applyEdit}
        onCancel={cancelEdit}
      >
        <ConditionStepsContext.Provider value={editing ? panelStepOptions : undefined}>
          {renderEditFields()}
        </ConditionStepsContext.Provider>
      </StepEditorPanel>
      {stepDialogs}
      {dialog}
    </section>
  );
};
